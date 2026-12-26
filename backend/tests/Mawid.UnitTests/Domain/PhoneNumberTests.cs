using Mawid.Domain.ValueObjects;

namespace Mawid.UnitTests.Domain;

public sealed class PhoneNumberTests
{
    [Theory]
    [InlineData("01012345678", "+201012345678")]
    [InlineData("+20 101 234 5678", "+201012345678")]
    [InlineData("0020 112 345 6789", "+201123456789")]
    [InlineData("201012345678", "+201012345678")]
    [InlineData("0101-234-5678", "+201012345678")]
    [InlineData("(010) 1234 5678", "+201012345678")]
    [InlineData("01212345678", "+201212345678")]
    [InlineData("01512345678", "+201512345678")]
    [InlineData("٠١٠١٢٣٤٥٦٧٨", "+201012345678")]
    [InlineData("۰۱۰۱۲۳۴۵۶۷۸", "+201012345678")]
    [InlineData("010١٢٣٤٥٦٧٨", "+201012345678")]
    public void Valid_numbers_are_normalized(string input, string expected)
    {
        PhoneNumber.TryParse(input, out var canonical).ShouldBeTrue();
        canonical.ShouldBe(expected);
        PhoneNumber.Parse(input).Value.ShouldBe(expected);
    }

    [Theory]
    [InlineData("0212345678")]
    [InlineData("010123456")]
    [InlineData("01312345678")]
    [InlineData("+966512345678")]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("abc")]
    [InlineData("010123456789")]
    [InlineData("+200101234567")]
    [InlineData("1012345678")]
    [InlineData("०१०१२३४५६७८")]
    public void Invalid_numbers_are_rejected(string input)
    {
        PhoneNumber.TryParse(input, out var canonical).ShouldBeFalse();
        canonical.ShouldBeNull();
        Should.Throw<FormatException>(() => PhoneNumber.Parse(input));
    }

    [Fact]
    public void Null_is_rejected()
    {
        PhoneNumber.TryParse(null, out _).ShouldBeFalse();
    }
}
