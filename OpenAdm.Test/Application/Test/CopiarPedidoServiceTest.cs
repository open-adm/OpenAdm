using OpenAdm.Application.HttpClient.Interfaces;
using OpenAdm.Application.Interfaces;
using OpenAdm.Application.Models.ConfiguracaoDoSistema;
using OpenAdm.Application.Models.Pedidos;
using OpenAdm.Application.Services.Pedidos;
using OpenAdm.Domain.Entities;
using OpenAdm.Domain.Entities.OpenAdm;
using OpenAdm.Domain.Enuns;
using OpenAdm.Domain.Interfaces;
using OpenAdm.Domain.Model;
using OpenAdm.Test.Domain.Builder;

namespace OpenAdm.Test.Application.Test;

public sealed class CopiarPedidoServiceTest
{
    private readonly Mock<IPedidoRepository> _pedidoRepository = new(MockBehavior.Strict);
    private readonly Mock<IEstoqueRepository> _estoqueRepository = new(MockBehavior.Strict);
    private readonly Mock<IItensPedidoRepository> _itensPedidoRepository = new(MockBehavior.Strict);
    private readonly CopiarPedidoService _service;
    private readonly Produto _produto;
    private readonly Pedido _origem;

    public CopiarPedidoServiceTest()
    {
        var configuracao = new Mock<IConfiguracaoDoSistemaService>(MockBehavior.Strict);
        configuracao.Setup(x => x.GetConfiguracaoDoSistemaAsync())
            .ReturnsAsync(new ConfiguracaoDoSistemaViewModel { VendaDeProdutoComEstoque = false });

        var criacao = new CreatePedidoService(
            _pedidoRepository.Object,
            Mock.Of<IProcessarPedidoService>(MockBehavior.Strict),
            Mock.Of<IItemTabelaDePrecoRepository>(MockBehavior.Strict),
            Mock.Of<ICarrinhoRepository>(MockBehavior.Strict),
            configuracao.Object,
            Mock.Of<IUsuarioAutenticado>(MockBehavior.Strict),
            _estoqueRepository.Object,
            Mock.Of<IConfiguracaoDeFreteService>(MockBehavior.Strict),
            _itensPedidoRepository.Object,
            Mock.Of<ICobrancaPedidoEcommerceRepository>(MockBehavior.Strict),
            Mock.Of<IHttpClientMercadoPagoSdk>(MockBehavior.Strict));

        _produto = ProdutoBuilder.Init().VendaSomenteComEstoqueDisponivel().Build();
        _origem = PedidoBuilder.Init().ComUsuario(UsuarioBuilder.Init().Build())
            .ComStatusPedido(StatusPedido.Entregue)
            .ComFrete(12m)
            .ComProdutos((_produto, 2m, 10m), (_produto, 2m, 15m), (_produto, 20m, 10m))
            .Build();
        _origem.ItensPedido[2].Inativar();

        _pedidoRepository.Setup(x => x.GetPedidoCompletoByIdAsync(_origem.Id)).ReturnsAsync(_origem);
        _service = new CopiarPedidoService(_pedidoRepository.Object, criacao, configuracao.Object);
    }

    [Fact]
    public async Task DeveRetornarResumoDoOriginalSemGravarPedido()
    {
        var resultado = await _service.ObterConfirmacaoAsync(_origem.Id);

        Assert.True(resultado is ConfirmacaoCopiaPedidoViewModel resumo
            && resumo == new ConfirmacaoCopiaPedidoViewModel(
                _origem.Id, _origem.Usuario.Nome, 50m, 4m, _origem.DataDeCriacao));
        _pedidoRepository.Verify(x => x.AddAsync(It.IsAny<Pedido>()), Times.Never);
    }

    [Fact]
    public async Task DeveGravarNovoPedidoQuandoSaldoDisponivelForIgualAQuantidade()
    {
        ConfigurarEstoque(fisico: 5, reservado: 1);
        Pedido? gravado = null;
        _pedidoRepository.Setup(x => x.AddAsync(It.IsAny<Pedido>()))
            .Callback<Pedido>(pedido => gravado = pedido)
            .ReturnsAsync((Pedido pedido) => pedido);

        var resultado = await _service.CopiarAsync(_origem.Id);

        var copia = Assert.IsType<Pedido>(gravado);
        Assert.True(resultado is ConfirmacaoCopiaPedidoViewModel resumo && resumo.Id == copia.Id);
        Assert.NotEqual(_origem.Id, copia.Id);
        Assert.Equal(_origem.UsuarioId, copia.UsuarioId);
        Assert.Equal(StatusPedido.Aberto, copia.StatusPedido);
        Assert.Equal(StatusPedido.Entregue, _origem.StatusPedido);
        Assert.Equal(2, copia.ItensPedido.Count);
        Assert.Equal(50m, copia.ValorTotal);
        var cobranca = Assert.IsType<CobrancaPedidoEcommerce>(copia.Cobranca);
        Assert.Equal(copia.Id, cobranca.PedidoId);
        Assert.Equal(62m, cobranca.Total);
        Assert.Equal(StatusCobrancaPedidoEcommerceEnum.ACobrar, cobranca.Status);
        Assert.True(cobranca.Ativo);
        Assert.Null(_origem.Cobranca);
        Assert.All(copia.ItensPedido, item =>
        {
            Assert.Equal(copia.Id, item.PedidoId);
            Assert.DoesNotContain(_origem.ItensPedido, original => original.Id == item.Id);
        });
        _pedidoRepository.Verify(x => x.AddAsync(It.IsAny<Pedido>()), Times.Once);
    }

    [Theory]
    [InlineData(3, 0)]
    [InlineData(5, 2)]
    public async Task DeveRecusarCopiaQuandoSaldoForMenorQueASomaDasLinhas(int fisico, int reservado)
    {
        ConfigurarEstoque(fisico, reservado);

        var resultado = await _service.CopiarAsync(_origem.Id);

        Assert.True(resultado is ErroResultado erro && erro.Tipo == TipoErroEnum.BadRequest
            && erro.Mensagem.Contains(_produto.Descricao));
        _pedidoRepository.Verify(x => x.AddAsync(It.IsAny<Pedido>()), Times.Never);
    }

    private void ConfigurarEstoque(decimal fisico, decimal reservado)
    {
        _estoqueRepository
            .Setup(x => x.GetPosicaoEstoqueDosProdutosAsync(It.Is<IList<Guid>>(ids =>
                ids.Count == 1 && ids[0] == _produto.Id)))
            .ReturnsAsync([EstoqueBuilder.Criar(_produto.Id, fisico)]);
        _itensPedidoRepository
            .Setup(x => x.ObterEstoquesReservadosAsync(It.Is<IEnumerable<Guid>>(ids =>
                ids.SequenceEqual(new[] { _produto.Id }))))
            .ReturnsAsync([new EstoqueReservadoModel(_produto.Id, null, null, reservado)]);
    }
}
