using System.Collections.Concurrent;
using System.Text.Encodings.Web;
using Aizen.Modules.Notification.Abstraction.Enum;
using Aizen.Modules.Notification.Domain.Entities;
using Aizen.Modules.Notification.Domain.Exceptions;
using Aizen.Modules.Notification.Domain.Interface.Repository;
using Aizen.Modules.Notification.Domain.Interface.Service;
using Aizen.Modules.Notification.Domain.Model;
using Microsoft.Extensions.Options;

namespace Aizen.Modules.Notification.Application.Services;

/// <summary>
/// Üretim ve (ileride) preview'in paylaştığı TEK strict renderer. Bkz. <see cref="ITemplateRenderer"/>.
/// </summary>
public sealed class TemplateRenderer : ITemplateRenderer
{
    private const string DefaultLocale     = "en";
    private const string DefaultLayoutCode = "DEFAULT";

    private readonly INotificationTemplateContentRepository _contentRepo;
    private readonly IEmailLayoutRepository                 _layoutRepo;
    private readonly ITemplateInterpolator                  _interpolator;
    private readonly IReadOnlyCollection<string>            _allowedDeepLinkHosts;
    private readonly IReadOnlyCollection<string>            _allowedDeepLinkSchemes;

    // Renderer is scoped. Keep one published source per channel and one layout for this
    // sequential fan-out. Never retain recipient variables, chosen locale or rendered HTML.
    private sealed record Source(string Code, List<NotificationTemplateContentEntity> Contents);
    private readonly ConcurrentDictionary<NotificationChannel, Source> _sources = new();
    private volatile EmailLayoutEntity? _lastLayout;

    // deepLinkOptions opsiyonel: verilmezse allowlist boş (yalnız göreli yollara izin). DI IOptions'ı enjekte eder.
    // baseUrlOptions (Notification bölümü) verilirse yapılandırılmış base URL host'ları ve mobil şema allowlist'e
    // OTOMATİK eklenir: sistemin KENDİ ürettiği admin/provider/owner linklerinin ayrıca
    // Notifications__DeepLink__AllowedHosts'a elle yazılması gerekmez (Wave 4A saha kırığı: base URL set edilip
    // allowlist unutulunca tüm mutlak linkli bildirimler rollback oluyordu).
    public TemplateRenderer(
        INotificationTemplateContentRepository contentRepo,
        IEmailLayoutRepository layoutRepo,
        ITemplateInterpolator interpolator,
        IOptions<DeepLinkOptions>? deepLinkOptions = null,
        IOptions<NotificationDeepLinkOptions>? baseUrlOptions = null)
    {
        _contentRepo  = contentRepo;
        _layoutRepo   = layoutRepo;
        _interpolator = interpolator;

        var hosts   = new List<string>(deepLinkOptions?.Value?.AllowedHosts   ?? new List<string>());
        var schemes = new List<string>(deepLinkOptions?.Value?.AllowedSchemes ?? new List<string>());

        var b = baseUrlOptions?.Value;
        if (b is not null)
        {
            foreach (var baseUrl in new[] { b.ProviderWebBaseUrl, b.AdminWebBaseUrl, b.OwnerWebBaseUrl, b.OwnerLinkBaseUrl, b.WebBaseUrl })
            {
                if (!string.IsNullOrWhiteSpace(baseUrl)
                    && Uri.TryCreate(baseUrl, UriKind.Absolute, out var uri)
                    && !hosts.Contains(uri.Host, StringComparer.OrdinalIgnoreCase))
                {
                    hosts.Add(uri.Host);
                }
            }

            if (!string.IsNullOrWhiteSpace(b.MobileScheme)
                && !schemes.Contains(b.MobileScheme, StringComparer.OrdinalIgnoreCase))
            {
                schemes.Add(b.MobileScheme);
            }
        }

        _allowedDeepLinkHosts   = hosts;
        _allowedDeepLinkSchemes = schemes;
    }

    public async Task<RenderedContent> RenderAsync(
        string templateCode,
        NotificationChannel channel,
        string locale,
        IReadOnlyDictionary<string, string> variables,
        CancellationToken ct = default)
    {
        var normalizedLocale = string.IsNullOrWhiteSpace(locale) ? DefaultLocale : locale.ToLowerInvariant();

        ct.ThrowIfCancellationRequested();
        if (!_sources.TryGetValue(channel, out var source) || source.Code != templateCode)
        {
            var rows = await _contentRepo.GetPublishedByTemplateCodeAndChannelAsync(templateCode, channel, ct);
            if (rows.Count == 0)
                throw new TemplateContentMissingException(templateCode, channel, normalizedLocale);

            source = new Source(templateCode, rows);
            _sources[channel] = source;
        }
        var published = source.Contents;

        // Fallback zinciri: istenen locale → 'en' → ilk Published. Bir locale içinde en yüksek Version seçilir.
        var content = Select(published, normalizedLocale);

        // Eksik değişkenleri tüm alanlar boyunca topla, sonra tek net hata ver. `vars` parametresi ile aynı fonksiyon
        // hem ham hem HTML-escape'li değer sözlüğüyle çağrılabilir (email gövdesi için escape'li).
        var missing = new List<string>();
        string RenderStrict(string? tpl, IReadOnlyDictionary<string, string> vars)
        {
            if (string.IsNullOrEmpty(tpl)) return string.Empty;
            var rendered = _interpolator.TryInterpolateStrict(tpl, vars, out var miss);
            if (rendered is null)
            {
                foreach (var k in miss)
                    if (!missing.Contains(k)) missing.Add(k);
                return string.Empty;
            }
            return rendered;
        }

        string title;
        string body;

        if (channel == NotificationChannel.Email)
        {
            // XSS: Email gövdesi HTML'dir → değişken DEĞERLERİ interpolasyondan ÖNCE HTML-encode edilir (şablon
            // markup'ı DEĞİL). Konu düz metindir → ham değerlerle render edilir. Eksik-placeholder davranışı değişmez
            // (anahtar kümesi aynı). DeepLink de ham değerlerle (aşağıda ayrıca scheme/host doğrulaması yapılır).
            var htmlEncodedVars = ToHtmlEncoded(variables);

            var subject   = RenderStrict(content.SubjectTemplate ?? content.TitleTemplate, variables);
            var innerHtml = RenderStrict(content.HtmlTemplate ?? content.BodyTemplate, htmlEncodedVars);

            var layoutCode = string.IsNullOrWhiteSpace(content.LayoutCode) ? DefaultLayoutCode : content.LayoutCode!;
            var layout = _lastLayout;
            if (layout is null || !layout.IsActive ||
                !string.Equals(layout.Code, layoutCode, StringComparison.OrdinalIgnoreCase))
            {
                layout = await _layoutRepo.GetActiveByCodeAsync(layoutCode, ct);
                if (layout is not null) _lastLayout = layout;
            }

            title = subject;
            body  = layout is not null
                ? layout.HtmlShell.Replace(EmailLayoutEntity.ContentPlaceholder, innerHtml, StringComparison.Ordinal)
                : innerHtml; // layout bulunamazsa sarma yapılmadan gövde kullanılır (güvenli geri düşüş)
        }
        else if (channel == NotificationChannel.Sms)
        {
            // Render-time savunma: SMS metni HTML içeremez ('<'). Taslak-kaydetme bunu zaten engeller; bu ek kat.
            SmsContentValidator.EnsureNoHtml(content.SmsTextTemplate ?? content.BodyTemplate, templateCode);
            title = string.Empty;
            body  = RenderStrict(content.SmsTextTemplate ?? content.BodyTemplate, variables);   // düz metin → escape yok
        }
        else // InApp / Push (düz metin → escape yok)
        {
            title = RenderStrict(content.TitleTemplate, variables);
            body  = RenderStrict(content.BodyTemplate, variables);
        }

        var deepLink = string.IsNullOrEmpty(content.DeepLinkTemplate)
            ? null
            : RenderStrict(content.DeepLinkTemplate, variables);

        if (missing.Count > 0)
            throw new TemplatePlaceholderMissingException(templateCode, missing);

        // Güvenlik: render edilen derin bağlantı yalnız göreli yol ya da izinli http/https host olabilir (javascript:/
        // data:/dış host/protokol-göreli reddedilir). Render tam başarılıysa doğrulanır.
        if (!string.IsNullOrEmpty(deepLink))
            DeepLinkValidator.Validate(deepLink, _allowedDeepLinkHosts, templateCode, _allowedDeepLinkSchemes);

        return new RenderedContent(title, body, string.IsNullOrEmpty(deepLink) ? null : deepLink);
    }

    // Değişken DEĞERLERİNİ HTML-encode eden bir kopya sözlük (anahtarlar aynı kalır → strict eksik-kontrolü değişmez).
    private static Dictionary<string, string> ToHtmlEncoded(IReadOnlyDictionary<string, string> variables)
    {
        var encoded = new Dictionary<string, string>(variables.Count);
        foreach (var kv in variables)
            encoded[kv.Key] = HtmlEncoder.Default.Encode(kv.Value ?? string.Empty);
        return encoded;
    }

    // Same priority as the former three ordered lookups, with no per-recipient sorting.
    private static NotificationTemplateContentEntity Select(List<NotificationTemplateContentEntity> published, string locale)
    {
        int Rank(NotificationTemplateContentEntity row) =>
            string.Equals(row.Locale, locale, StringComparison.OrdinalIgnoreCase) ? 2 :
            string.Equals(row.Locale, DefaultLocale, StringComparison.OrdinalIgnoreCase) ? 1 : 0;

        var best = published[0]; // Empty lists are rejected before caching.
        var rank = Rank(best);
        for (var i = 1; i < published.Count; i++)
        {
            var candidate = published[i];
            var candidateRank = Rank(candidate);
            if (candidateRank < rank) continue;
            if (candidateRank == rank && (candidate.Version < best.Version ||
                (candidate.Version == best.Version && candidate.Id <= best.Id))) continue;
            best = candidate;
            rank = candidateRank;
        }
        return best;
    }
}
