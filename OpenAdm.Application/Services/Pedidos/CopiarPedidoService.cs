using OpenAdm.Application.Interfaces;
using OpenAdm.Application.Interfaces.Pedidos;
using OpenAdm.Application.Models.Pedidos;
using OpenAdm.Domain.Entities;
using OpenAdm.Domain.Entities.OpenAdm;
using OpenAdm.Domain.Enuns;
using OpenAdm.Domain.Interfaces;
using OpenAdm.Domain.Model;

namespace OpenAdm.Application.Services.Pedidos;

public sealed class CopiarPedidoService(
    IPedidoRepository pedidoRepository,
    ICreatePedidoService createPedidoService,
    IConfiguracaoDoSistemaService configuracaoDoSistemaService)
{
    public async Task<Resultado<ConfirmacaoCopiaPedidoViewModel>> ObterConfirmacaoAsync(Guid pedidoId)
    {
        var pedido = await pedidoRepository.GetPedidoCompletoByIdAsync(pedidoId);
        if (pedido is null)
        {
            return PedidoNaoLocalizado();
        }

        return MapearResumo(pedido, pedido.Usuario.Nome);
    }

    public async Task<Resultado<ConfirmacaoCopiaPedidoViewModel>> CopiarAsync(Guid pedidoId)
    {
        var origem = await pedidoRepository.GetPedidoCompletoByIdAsync(pedidoId);
        if (origem is null)
        {
            return PedidoNaoLocalizado();
        }

        var copia = origem.Copiar();
        if (copia.ItensPedido.Count == 0)
        {
            return new ErroResultado
            {
                Tipo = TipoErroEnum.BadRequest,
                Mensagem = "O pedido original não possui itens ativos com quantidade positiva."
            };
        }

        var produtos = origem.ItensPedido.Select(item => item.Produto)
            .DistinctBy(produto => produto.Id)
            .ToDictionary(produto => produto.Id);
        var itensParaValidar = copia.ItensPedido.Select(item =>
            (produtos[item.ProdutoId], item.PesoId, item.TamanhoId, item.Quantidade));
        var configuracao = await configuracaoDoSistemaService.GetConfiguracaoDoSistemaAsync();
        var erroEstoque = await createPedidoService.ValidarEstoqueAsync(
            itensParaValidar, configuracao.VendaDeProdutoComEstoque);

        if (erroEstoque is not null)
        {
            return new ErroResultado { Tipo = TipoErroEnum.BadRequest, Mensagem = erroEstoque };
        }

        copia.Cobranca = CobrancaPedidoEcommerce.Novo(copia.Id, copia.ValorTotalCobrar);
        await pedidoRepository.AddAsync(copia);
        return MapearResumo(copia, origem.Usuario.Nome);
    }

    private static ConfirmacaoCopiaPedidoViewModel MapearResumo(Pedido pedido, string usuarioNome)
    {
        return new ConfirmacaoCopiaPedidoViewModel(
            pedido.Id,
            usuarioNome,
            pedido.ValorTotal,
            pedido.ItensPedido.Where(item => item.Ativo).Sum(item => item.Quantidade),
            pedido.DataDeCriacao);
    }

    private static ErroResultado PedidoNaoLocalizado()
    {
        return new ErroResultado { Tipo = TipoErroEnum.NotFound, Mensagem = "Pedido não localizado." };
    }
}
