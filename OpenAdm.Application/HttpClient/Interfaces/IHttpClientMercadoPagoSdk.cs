namespace OpenAdm.Application.HttpClient.Interfaces;

public interface IHttpClientMercadoPagoSdk
{
    Task<CriarPreferenciaResponse> CriarPreferenciaAsync(CriarPreferenciaRequest request, Guid pedidoId);
}

public sealed class CriarPreferenciaResponse
{
    public string PreferenceId { get; set; } = string.Empty;
    public string InitPoint { get; set; } = string.Empty;
}

public sealed class CriarPreferenciaRequest
{
    public List<PreferenciaItemRequest> Itens { get; set; } = [];
}

public sealed class PreferenciaItemRequest
{
    public string Id { get; set; } = string.Empty;
    public string Titulo { get; set; } = string.Empty;
    public string? Descricao { get; set; }
    public string? CategoriaId { get; set; }
    public string? UrlImagem { get; set; }
    public int Quantidade { get; set; }
    public decimal ValorUnitario { get; set; }
}