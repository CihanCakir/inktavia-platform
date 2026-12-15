using Aizen.Core.AI.Text;
using FluentAssertions;

namespace Aizen.Core.AI.UnitTests;

public sealed class SearchTextNormalizerTests
{
    [Theory]
    [InlineData("Yağ değişimi", "yag degisimi")]
    [InlineData("YAĞ DEĞİŞİMİ", "yag degisimi")]
    [InlineData("Işık ve İskele", "isik iskele")]
    [InlineData("Şanzıman, Çapa; Öğle — Ünite!", "sanziman capa ogle unite")]
    [InlineData("Volvo D2-40 impeller", "volvo d2 40 impeller")]
    [InlineData("  ", "")]
    public void Folds_case_diacritics_and_punctuation(string input, string expected)
        => SearchTextNormalizer.Normalize(input).Should().Be(expected);

    [Fact]
    public void Drops_common_stop_words_in_both_languages()
        => SearchTextNormalizer.Tokenize("motor ve şaft for the boat").Should().Equal("motor", "saft", "boat");
}
