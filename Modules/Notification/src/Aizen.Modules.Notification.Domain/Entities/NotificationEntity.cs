using Aizen.Core.Domain;
using Aizen.Modules.Notification.Abstraction.Enum;

namespace Aizen.Modules.Notification.Domain.Entities;

public sealed class NotificationEntity : AizenEntity
{
    public long                RecipientUserId     { get; private set; }
    public NotificationType    Type                { get; private set; }
    public NotificationChannel Channel             { get; private set; }
    public string              TemplateCode        { get; private set; } = default!;
    public string              Title               { get; private set; } = default!;
    public string              Body                { get; private set; } = default!;
    public NotificationStatus  Status              { get; private set; }
    public string?             DeliveryProviderRef { get; private set; }
    public string?             MetadataJson        { get; private set; }
    /// <summary>Routable entity kind for deep-link (e.g. "ServiceRequest","Job","Message","CargoDry","Payment","Milestone"). Nullable.</summary>
    public string?             ReferenceType       { get; private set; }
    /// <summary>Id of the referenced entity for deep-link. Nullable.</summary>
    public long?               ReferenceId         { get; private set; }
    /// <summary>Bu bildirimin render edildiği locale (bölge-siz "tr"/"en"). Eski satırlar için 'en' geriye doldurulur.</summary>
    public string              Locale              { get; private set; } = "en";
    /// <summary>Render edilmiş derin bağlantı (DeepLinkTemplate çıktısı). Nullable.</summary>
    public string?             DeepLink            { get; private set; }
    /// <summary>Faz 28.6 — bu satır bir admin kampanyasından üretildiyse kampanya id'si (FK, nullable). Aksi halde null.</summary>
    public long?               CampaignId          { get; private set; }
    public DateTimeOffset      CreatedAt           { get; private set; }
    public DateTimeOffset?     SentAt              { get; private set; }
    public DateTimeOffset?     ReadAt              { get; private set; }

    private string? _transientBody;
    private string? _transientTitle;

    public void PrepareSensitiveDelivery()
    {
        _transientBody = Body;
        _transientTitle = Title;
        Body = "[redacted]";
        Title = "[redacted]";
        DeepLink = null;
    }

    public string DeliveryBody() => _transientBody ?? Body;
    public string DeliveryTitle() => _transientTitle ?? Title;
    public void ClearDeliveryContent() => (_transientBody, _transientTitle) = (null, null);

    private NotificationEntity() { }

    public static NotificationEntity Create(
        long recipientUserId,
        NotificationType type,
        NotificationChannel channel,
        string templateCode,
        string title,
        string body,
        string? metadataJson = null,
        string? referenceType = null,
        long? referenceId = null,
        string? locale = null,
        string? deepLink = null,
        long? campaignId = null)
    {
        return new NotificationEntity
        {
            RecipientUserId = recipientUserId,
            Type            = type,
            Channel         = channel,
            TemplateCode    = templateCode,
            Title           = title,
            Body            = body,
            Status          = NotificationStatus.Pending,
            MetadataJson    = metadataJson,
            ReferenceType   = referenceType,
            ReferenceId     = referenceId,
            // locale verilmezse 'en' (eski davranışla uyumlu); DeepLink render sonucu, yoksa null.
            Locale          = string.IsNullOrWhiteSpace(locale) ? "en" : locale.ToLowerInvariant(),
            DeepLink        = deepLink,
            CampaignId      = campaignId,
            CreatedAt       = DateTimeOffset.UtcNow,
        };
    }

    /// <summary>Dev/seed only: create with explicit CreatedAt/ReadAt for realistic display seeding.</summary>
    public static NotificationEntity CreateSeed(
        long recipientUserId,
        NotificationType type,
        NotificationChannel channel,
        string templateCode,
        string title,
        string body,
        string? metadataJson,
        DateTimeOffset createdAtUtc,
        DateTimeOffset? readAtUtc,
        string? referenceType = null,
        long? referenceId = null,
        string? locale = null,
        string? deepLink = null)
    {
        return new NotificationEntity
        {
            RecipientUserId = recipientUserId,
            Type            = type,
            Channel         = channel,
            TemplateCode    = templateCode,
            Title           = title,
            Body            = body,
            MetadataJson    = metadataJson,
            ReferenceType   = referenceType,
            ReferenceId     = referenceId,
            Locale          = string.IsNullOrWhiteSpace(locale) ? "en" : locale.ToLowerInvariant(),
            DeepLink        = deepLink,
            // FAZ16 (#34): seed satırları "iletilmiş" bildirimleri temsil eder → Status daima Sent (gönderim durumu).
            // Okunmuşluk ayrı kolon ReadAt ile taşınır; Status artık okundu diye Read'e ezilmez.
            Status          = NotificationStatus.Sent,
            CreatedAt       = createdAtUtc,
            SentAt          = createdAtUtc,
            ReadAt          = readAtUtc,
        };
    }

    // FAZ15 (#34) — DEĞİŞMEZ: Pending satırı = e-posta HİÇ gönderilmedi.
    // Gönderim denemesi transport'a gitmeden ÖNCE satır bu metotla Pending'ten çıkarılıp KALICI yazılır; böylece
    // SendMailAsync başarıyla dönüp sonucu (Sent/Failed) yazılamadan çökme olursa satır 'Sending' kalır (denendi,
    // sonuç belirsiz) — asla "hiç denenmemiş" gibi görünen Pending değil.
    public void MarkAsSending() => Status = NotificationStatus.Sending;

    public void MarkAsSent(string? providerRef = null)
    {
        Status              = NotificationStatus.Sent;
        SentAt              = DateTimeOffset.UtcNow;
        DeliveryProviderRef = providerRef;
    }

    public void MarkAsFailed() => Status = NotificationStatus.Failed;

    /// <summary>
    /// Faz 28.7 — teslim edilemez satırı (ör. SMS için telefon yok) Failed işaretler VE sebebi taşıyan MetadataJson'ı
    /// yazar (missing-locale dürüstlük kuralı: neden başarısız olduğu satırda görünür). Çağıran birleşmiş JSON'u üretir.
    /// </summary>
    public void MarkAsFailed(string failureMetadataJson)
    {
        Status       = NotificationStatus.Failed;
        MetadataJson = failureMetadataJson;
    }

    // FAZ16 (#34) — okunmuşluk ile GÖNDERİM DURUMU ayrı gerçeklerdir; artık aynı kolonu paylaşmazlar.
    // Okunmuşluk YALNIZ ReadAt ile taşınır (IsRead + liste/sayaç sorguları hep ReadAt'e bakar). Status yalnız
    // gönderim yaşam döngüsünü (Pending/Sending/Sent/Failed) tutar. Okundu diye Status'ü Read'e EZMEK "iletildi mi?"
    // gerçeğini yok ederdi (bu fazın tüm amacı onu korumak). Read=4 enum değeri eski satırlar için geride kalır ama
    // artık runtime'da YAZILMAZ.
    public void MarkAsRead()
    {
        if (IsRead) return;
        ReadAt = DateTimeOffset.UtcNow;
    }

    public bool IsRead => ReadAt.HasValue;

    public void RedactBody(string redactedBody) => Body = redactedBody;
}
