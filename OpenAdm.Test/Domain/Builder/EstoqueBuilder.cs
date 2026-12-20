using OpenAdm.Domain.Entities;

namespace OpenAdm.Test.Domain.Builder;

public static class EstoqueBuilder
{
    public static Estoque Criar(Guid produtoId, decimal quantidade)
    {
        return Estoque.NovoEstoque(quantidade, produtoId, tamanhoId: null, pesoId: null);
    }
}
