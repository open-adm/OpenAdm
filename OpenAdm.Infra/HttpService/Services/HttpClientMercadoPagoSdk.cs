using MercadoPago.Client;
using MercadoPago.Client.Preference;
using MercadoPago.Config;
using MercadoPago.Resource.Preference;
using Microsoft.Extensions.Configuration;
using OpenAdm.Application.HttpClient.Interfaces;

namespace OpenAdm.Infra.HttpService.Services;

public class HttpClientMercadoPagoSdk : IHttpClientMercadoPagoSdk
{
    private readonly IConfiguration _configuration;

    public HttpClientMercadoPagoSdk(IConfiguration configuration)
    {
        _configuration = configuration;

        MercadoPagoConfig.AccessToken = _configuration["MercadoPago:AccessToken"];
    }

    private RequestOptions RequestOptionsMercadoPago()
    {
        var requestOptions = new RequestOptions();

        requestOptions.CustomHeaders.Add(
            "x-integrator-id",
            _configuration["MercadoPago:IntegratorId"]
        );

        return requestOptions;
    }

    public async Task<CriarPreferenciaResponse> CriarPreferenciaAsync(CriarPreferenciaRequest request, Guid pedidoId)
    {
        var preferenceRequest = new PreferenceRequest
        {
            PaymentMethods = new()
            {
                Installments = 6,
                ExcludedPaymentMethods = new List<PreferencePaymentMethodRequest>()
                {
                    new()
                    {
                        Id = "visa"
                    }
                }
            },
            Items = request.Itens.Select(item => new PreferenceItemRequest
            {
                Id = item.Id,
                Title = item.Titulo,
                Description = item.Descricao,
                CategoryId = item.CategoriaId,
                PictureUrl = item.UrlImagem,
                Quantity = item.Quantidade,
                UnitPrice = item.ValorUnitario,
                CurrencyId = "BRL"
            }).ToList(),
            BackUrls = new()
            {
                Success = _configuration["MercadoPago:BackUrlSuccess"],
                Failure = _configuration["MercadoPago:BackUrlFailure"],
                Pending = _configuration["MercadoPago:BackUrlPending"]
            },
            AutoReturn = _configuration["MercadoPago:AutoReturn"],
            NotificationUrl = _configuration["MercadoPago:NotificationUrl"],
            ExternalReference = _configuration["MercadoPago:ExternalReference"],
            Metadata = new Dictionary<string, object>()
            {
                { "pedido_id", pedidoId.ToString() }
            }
        };

        PreferenceClient client = new();

        Preference preference = await client.CreateAsync(preferenceRequest, RequestOptionsMercadoPago());

        return new CriarPreferenciaResponse
        {
            PreferenceId = preference.Id,
            InitPoint = preference.InitPoint
        };
    }
}