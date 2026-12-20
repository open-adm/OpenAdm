namespace OpenAdm.Application.Models.Pedidos;

public sealed record ConfirmacaoCopiaPedidoViewModel(
    Guid Id,
    string UsuarioNome,
    decimal ValorTotal,
    decimal QuantidadeDeItens,
    DateTime DataDeCadastro);
