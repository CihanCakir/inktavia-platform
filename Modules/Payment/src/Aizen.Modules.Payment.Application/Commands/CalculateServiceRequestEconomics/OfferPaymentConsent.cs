using Aizen.Core.Infrastructure.Exception;
using Aizen.Modules.Payment.Abstraction.Interface;
using Aizen.Modules.Payment.Abstraction.Model;
using Aizen.Modules.Payment.Abstraction.RemoteCall.Requests;

namespace Aizen.Modules.Payment.Application.Commands.CalculateServiceRequestEconomics;

public static class OfferPaymentConsent
{
    // The offer workflow commits the assignment and ledger immediately. A hosted checkout needs
    // its own pending state, client handoff and verified callback before either can be committed.
    public static void RequireSynchronousCheckout(IPaymentGatewayProvider gateway)
    {
        if (!gateway.SupportsCaptureAtInit)
            throw new AizenBusinessException("This offer requires a payment method with confirmed immediate capture.");
    }

    public static void RequireCapture(CheckoutInitResult result)
    {
        if (!result.IsSuccess || !result.CapturedAtInit || string.IsNullOrWhiteSpace(result.GatewayReference) ||
            !string.IsNullOrEmpty(result.CheckoutFormContent) || !string.IsNullOrEmpty(result.RedirectUrl))
            throw new AizenBusinessException((int)Abstraction.Enum.PaymentErrorCode.GatewayInitiationFailed);
    }

    public static void RequireMatch(CalculateServiceRequestEconomicsRemoteCallRequest request,
        decimal amount, string currency)
    {
        if (request.ExpectedTotal is not > 0m || request.ExpectedTotal != amount ||
            amount != decimal.Round(amount, 2) || string.IsNullOrWhiteSpace(currency) ||
            !string.Equals(request.ExpectedCurrencyCode, currency, StringComparison.Ordinal) ||
            !string.Equals(request.CurrencyCode, currency, StringComparison.Ordinal))
            throw new AizenBusinessException("Payment total or currency changed. Refresh and confirm the price again.");
    }

    public static void ValidateContext(CalculateServiceRequestEconomicsRemoteCallRequest request, bool changeOrder)
    {
        var key = $"SR-{request.ServiceRequestId}-OFFER-{request.OfferId}";
        var prefix = key + "-CO-";
        if (changeOrder
            ? !request.IdempotencyKey.StartsWith(prefix, StringComparison.Ordinal) ||
              !long.TryParse(request.IdempotencyKey[prefix.Length..], out var id) || id <= 0 ||
              request.IdempotencyKey != prefix + id
            : request.IdempotencyKey != key)
            throw new AizenBusinessException("Invalid payment context.");
    }
}
