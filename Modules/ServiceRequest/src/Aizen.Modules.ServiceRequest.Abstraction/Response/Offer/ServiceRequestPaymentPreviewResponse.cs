namespace Aizen.Modules.ServiceRequest.Abstraction.Response.Offer;

public sealed record ServiceRequestPaymentPreviewResponse(
    decimal ServiceAmount, decimal PlatformFeeNet, decimal PlatformFeeVat,
    decimal CustomerTotalAmount, string CurrencyCode);
