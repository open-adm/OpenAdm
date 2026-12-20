using Microsoft.AspNetCore.Mvc;
using OpenAdm.Api.Attributes;
using OpenAdm.Api.Extensions;
using OpenAdm.Application.Models.Pedidos;
using OpenAdm.Application.Services.Pedidos;
using OpenAdm.Domain.Model;

namespace OpenAdm.Api.Controllers.Pedidos;

[ApiController]
[Route("pedidos-adm/{pedidoId:guid}/copiar")]
[Autentica]
[AcessoParceiro]
[IsFuncionario]
public sealed class CopiarPedidoController(CopiarPedidoService copiarPedidoService) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<ConfirmacaoCopiaPedidoViewModel>(200)]
    [ProducesResponseType<ErroResultado>(404)]
    public async Task<IResult> ObterConfirmacao(Guid pedidoId)
    {
        var resultado = await copiarPedidoService.ObterConfirmacaoAsync(pedidoId);
        return resultado.ToIResult();
    }

    [HttpPost]
    [ProducesResponseType<ConfirmacaoCopiaPedidoViewModel>(200)]
    [ProducesResponseType<ErroResultado>(400)]
    [ProducesResponseType<ErroResultado>(404)]
    public async Task<IResult> Copiar(Guid pedidoId)
    {
        var resultado = await copiarPedidoService.CopiarAsync(pedidoId);
        return resultado.ToIResult();
    }
}
