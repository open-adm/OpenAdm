using OpenAdm.Application.Dtos.Pedidos;
using OpenAdm.Application.HttpClient.Interfaces;
using OpenAdm.Application.Interfaces;
using OpenAdm.Application.Interfaces.Pedidos;
using OpenAdm.Application.Models.Pedidos;
using OpenAdm.Domain.Entities;
using OpenAdm.Domain.Entities.OpenAdm;
using OpenAdm.Domain.Enuns;
using OpenAdm.Domain.Interfaces;
using OpenAdm.Domain.Model;

namespace OpenAdm.Application.Services.Pedidos;

public sealed class CreatePedidoService : ICreatePedidoService
{
    private readonly IPedidoRepository _pedidoRepository;
    private readonly IProcessarPedidoService _processarPedidoService;
    private readonly IItemTabelaDePrecoRepository _itemTabelaDePrecoRepository;
    private readonly ICarrinhoRepository _carrinhoRepository;
    private readonly IConfiguracaoDoSistemaService _configuracaoDoSistemaService;
    private readonly IUsuarioAutenticado _usuarioAutenticado;
    private readonly IEstoqueRepository _estoqueRepository;
    private readonly IConfiguracaoDeFreteService _configuracaoDeFreteService;
    private readonly IItensPedidoRepository _itensPedidoRepository;
    private readonly ICobrancaPedidoEcommerceRepository _cobrancaPedidoEcommerceRepository;
    private readonly IHttpClientMercadoPagoSdk _httpClientMercadoPagoSdk;

    public CreatePedidoService(
        IPedidoRepository pedidoRepository,
        IProcessarPedidoService processarPedidoService,
        IItemTabelaDePrecoRepository itemTabelaDePrecoRepository,
        ICarrinhoRepository carrinhoRepository,
        IConfiguracaoDoSistemaService configuracaoDoSistemaService,
        IUsuarioAutenticado usuarioAutenticado,
        IEstoqueRepository estoqueRepository,
        IConfiguracaoDeFreteService configuracaoDeFreteService,
        IItensPedidoRepository itensPedidoRepository,
        ICobrancaPedidoEcommerceRepository cobrancaPedidoEcommerceRepository,
        IHttpClientMercadoPagoSdk httpClientMercadoPagoSdk)
    {
        _pedidoRepository = pedidoRepository;
        _processarPedidoService = processarPedidoService;
        _itemTabelaDePrecoRepository = itemTabelaDePrecoRepository;
        _carrinhoRepository = carrinhoRepository;
        _configuracaoDoSistemaService = configuracaoDoSistemaService;
        _usuarioAutenticado = usuarioAutenticado;
        _estoqueRepository = estoqueRepository;
        _configuracaoDeFreteService = configuracaoDeFreteService;
        _itensPedidoRepository = itensPedidoRepository;
        _cobrancaPedidoEcommerceRepository = cobrancaPedidoEcommerceRepository;
        _httpClientMercadoPagoSdk = httpClientMercadoPagoSdk;
    }

    public async Task<ResultPartner<CriarPedidoViewModel>> CreatePedidoAsync(PedidoCreateDto pedidoCreateDto)
    {
        var erro = pedidoCreateDto.Validar();
        if (!string.IsNullOrEmpty(erro))
        {
            return (ResultPartner<CriarPedidoViewModel>)erro;
        }

        var usuario = await _usuarioAutenticado.GetUsuarioAutenticadoAsync();

        var erroAcesso = usuario.ValidarAcessoEcommerce();
        if (erroAcesso is not null)
        {
            return (ResultPartner<CriarPedidoViewModel>)erroAcesso;
        }

        var cobraFrete = await _configuracaoDeFreteService.CobrarAsync();

        if (cobraFrete.Cobrar &&
            (!pedidoCreateDto.FreteId.HasValue || pedidoCreateDto.FreteId.Value == 0 ||
             !pedidoCreateDto.ValorFrete.HasValue || pedidoCreateDto.ValorFrete.Value == 0))
        {
            return (ResultPartner<CriarPedidoViewModel>)
                $"Seu pedido não foi selecionado um frete";
        }

        var configuracaoDePedido = await _configuracaoDoSistemaService.GetConfiguracaoDoSistemaAsync();

        var total = pedidoCreateDto.ItensQuantidadesValidas.Sum(x => x.Quantidade * x.ValorUnitario);

        var pedidoMinimo = usuario.IsAtacado
            ? configuracaoDePedido.PedidoMinimoAtacado
            : configuracaoDePedido.PedidoMinimoVarejo;

        if (pedidoMinimo > total)
        {
            return (ResultPartner<CriarPedidoViewModel>)
                $"Seu pedido não atingiu o mínimo configurado que é de: {pedidoMinimo} reais";
        }

        var date = DateTime.UtcNow;
        var pedido = new Pedido(Guid.NewGuid(), date, date, 0, StatusPedido.Aberto, usuario.Id, null);

        var produtosIds = pedidoCreateDto.ItensQuantidadesValidas.Select(x => x.ProdutoId).Distinct().ToList();
        var itensTabelaDePreco = await _itemTabelaDePrecoRepository.GetItensTabelaDePrecoByIdProdutosAsync(produtosIds);

        var itensTabelaDePrecoDictionary = itensTabelaDePreco
            .ToDictionary(x => (x.ProdutoId, x.PesoId, x.TamanhoId));

        var itensParaValidar = new List<(Produto Produto, Guid? PesoId, Guid? TamanhoId, decimal Quantidade)>();
        foreach (var item in pedidoCreateDto.ItensQuantidadesValidas)
        {
            if (!itensTabelaDePrecoDictionary.TryGetValue((item.ProdutoId, item.PesoId, item.TamanhoId),
                    out var itemTabela))
            {
                return (ResultPartner<CriarPedidoViewModel>)
                    $"Não foi possível localizar o preço do produto: {item.ProdutoId}";
            }

            item.ValorUnitario = usuario.IsAtacado ? itemTabela.ValorUnitarioAtacado : itemTabela.ValorUnitarioVarejo;
            itensParaValidar.Add((itemTabela.Produto, item.PesoId, item.TamanhoId, item.Quantidade));
        }

        var erroEstoque = await ValidarEstoqueAsync(itensParaValidar, configuracaoDePedido.VendaDeProdutoComEstoque);
        if (erroEstoque is not null)
        {
            return (ResultPartner<CriarPedidoViewModel>)erroEstoque;
        }

        pedido.ProcessarItensPedido(pedidoCreateDto.ItensQuantidadesValidas);

        pedido.EnderecoEntrega = new EnderecoEntregaPedido(
            cep: pedidoCreateDto.EnderecoEntrega.Cep,
            logradouro: pedidoCreateDto.EnderecoEntrega.Logradouro,
            bairro: pedidoCreateDto.EnderecoEntrega.Bairro,
            localidade: pedidoCreateDto.EnderecoEntrega.Localidade,
            complemento: pedidoCreateDto.EnderecoEntrega.Complemento ?? "",
            numero: pedidoCreateDto.EnderecoEntrega.Numero,
            uf: pedidoCreateDto.EnderecoEntrega.Uf,
            pedidoId: pedido.Id,
            valorFrete: pedidoCreateDto.ValorFrete ?? 0,
            tipoFrete: pedidoCreateDto.FreteId?.ToString() ?? "",
            id: Guid.NewGuid());

        await _pedidoRepository.AddAsync(pedido);
        await _carrinhoRepository.DeleteCarrinhoAsync(pedido.UsuarioId.ToString());
        await _processarPedidoService.ProcessarCreateAsync(pedido.Id, configuracaoDePedido);

        var resultado = new CriarPedidoViewModel()
        {
            Pedido = new PedidoViewModel().ForModel(pedido),
            Message = "Pedido cadastrado com sucesso!",
        };

        var cobranca = CobrancaPedidoEcommerce.Novo(
            pedido.Id,
            pedido.ValorTotalCobrar);

        await _cobrancaPedidoEcommerceRepository.AddAsync(cobranca);
        await _cobrancaPedidoEcommerceRepository.SaveChangesAsync();

        resultado.Redirect = $"/pedido/cobranca/{pedido.Id}";

        foreach (var item in pedido.ItensPedido)
        {
            item.Produto = itensParaValidar.FirstOrDefault(x => x.Produto.Id == item.ProdutoId).Produto;
        }

        var resultadoMercadoPago = await _httpClientMercadoPagoSdk.CriarPreferenciaAsync(new()
        {
            Itens = pedido.ItensPedido
                .Select(x => new PreferenciaItemRequest()
                {
                    CategoriaId = x.Produto.CategoriaId.ToString(),
                    Descricao = x.Produto.Descricao,
                    Id = x.Produto.Id.ToString(),
                    Quantidade = (int)x.Quantidade,
                    Titulo = x.Produto.Descricao,
                    UrlImagem = x.Produto.UrlFoto,
                    ValorUnitario = x.ValorUnitario
                }).ToList()
        }, pedido.Id);

        resultado.InitPoint = resultadoMercadoPago.InitPoint;
        resultado.PrefenciaId = resultadoMercadoPago.PreferenceId;

        return (ResultPartner<CriarPedidoViewModel>)resultado;
    }

    public async Task<string?> ValidarEstoqueAsync(
        IEnumerable<(Produto Produto, Guid? PesoId, Guid? TamanhoId, decimal Quantidade)> itens,
        bool vendaDeProdutoComEstoque)
    {
        var itensComControle = itens
            .Where(item => item.Produto.ExigeEstoqueDisponivel(vendaDeProdutoComEstoque))
            .ToList();

        if (itensComControle.Count == 0)
        {
            return null;
        }

        var produtosIds = itensComControle.Select(item => item.Produto.Id).Distinct().ToList();
        var estoques = await _estoqueRepository.GetPosicaoEstoqueDosProdutosAsync(produtosIds);
        var reservas = await _itensPedidoRepository.ObterEstoquesReservadosAsync(produtosIds);
        var estoquesPorVariacao = estoques.ToDictionary(x => (x.ProdutoId, x.PesoId, x.TamanhoId));
        var reservasPorVariacao = reservas.ToDictionary(x => (x.ProdutoId, x.PesoId, x.TamanhoId));

        foreach (var variacao in itensComControle.GroupBy(item => (item.Produto.Id, item.PesoId, item.TamanhoId)))
        {
            var produto = variacao.First().Produto;
            if (!estoquesPorVariacao.TryGetValue(variacao.Key, out var estoque))
            {
                return $"Não foi possível localizar o estoque do produto: {produto.Descricao}";
            }

            reservasPorVariacao.TryGetValue(variacao.Key, out var reserva);
            var posicao = new PosicaoEstoqueModel(estoque.Quantidade, reserva?.QuantidadeReservada ?? 0, true);
            if (!posicao.PossuiDisponivel(variacao.Sum(item => item.Quantidade)))
            {
                return
                    $"Não há estoque disponível do produto: {produto.Descricao}, a quantidade disponível é : {posicao.Disponivel}";
            }
        }

        return null;
    }
}