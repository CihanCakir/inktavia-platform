using Aizen.Core.AI.Abstraction.Privacy;
using Aizen.Core.AI.Privacy;
using FluentAssertions;

namespace Aizen.Core.AI.UnitTests;

public sealed class RedactorTests
{
    private readonly RegexSensitiveDataRedactor _redactor = new();

    [Theory]
    [InlineData("Mail: kaptan.ali@example.com.tr", "Mail: [EMAIL]", SensitiveDataKind.Email)]
    [InlineData("Ara 0532 123 45 67 lütfen", "Ara [PHONE] lütfen", SensitiveDataKind.Phone)]
    [InlineData("Ara +90 532 123 45 67", "Ara [PHONE]", SensitiveDataKind.Phone)]
    [InlineData("Cep 5321234567.", "Cep [PHONE].", SensitiveDataKind.Phone)]
    [InlineData("Ofis 0212 555 12 34", "Ofis [PHONE]", SensitiveDataKind.Phone)]
    [InlineData("UK +44 20 7946 0958", "UK [PHONE]", SensitiveDataKind.Phone)]
    [InlineData("IBAN TR33 0006 1005 1978 6457 8413 26 hesabına", "IBAN [IBAN] hesabına", SensitiveDataKind.Iban)]
    [InlineData("TCKN 10000000146", "TCKN [NATIONAL_ID]", SensitiveDataKind.NationalId)]
    [InlineData("Kart 4111 1111 1111 1111", "Kart [CARD]", SensitiveDataKind.PaymentCard)]
    public void Replaces_personal_data(string input, string expected, SensitiveDataKind kind)
    {
        var result = _redactor.Redact(input);

        result.Text.Should().Be(expected);
        result.Findings.Should().ContainKey(kind).WhoseValue.Should().Be(1);
    }

    [Theory]
    [InlineData("Parça no 3581234567, seri 12345, motor saati 1250")]
    [InlineData("Geçersiz kimlik 12345678901")]
    [InlineData("Geçersiz IBAN TR33 0006 1005 1978 6457 8413 27")]
    [InlineData("Geçersiz kart 4111 1111 1111 1112")]
    [InlineData("Volvo Penta D2-40 ve 2026-11-25 tarihli servis")]
    public void Keeps_numbers_that_fail_the_checks(string input)
    {
        var result = _redactor.Redact(input);

        result.Text.Should().Be(input);
        result.Changed.Should().BeFalse();
    }

    [Fact]
    public void Counts_every_value()
    {
        var result = _redactor.Redact("a@b.co ve c@d.co, tel 0532 111 22 33");

        result.Text.Should().Be("[EMAIL] ve [EMAIL], tel [PHONE]");
        result.Findings[SensitiveDataKind.Email].Should().Be(2);
        result.Findings[SensitiveDataKind.Phone].Should().Be(1);
    }

    [Fact]
    public void Empty_input_is_returned_as_is()
        => _redactor.Redact(string.Empty).Changed.Should().BeFalse();
}
