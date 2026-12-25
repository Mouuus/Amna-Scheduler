using AmnaScheduler.Api.Bookings;

namespace AmnaScheduler.Tests;

public class BookingValidationTests
{
    [Theory]
    [InlineData("01012345678", "01012345678")]
    [InlineData("010 1234 5678", "01012345678")]
    [InlineData("010-1234-5678", "01012345678")]
    [InlineData("+201012345678", "01012345678")]
    [InlineData("00201012345678", "01012345678")]
    [InlineData("201012345678", "01012345678")]
    public void Normalizes_common_phone_formats(string input, string expected)
    {
        Assert.Equal(expected, BookingValidation.NormalizePhone(input));
    }

    [Theory]
    [InlineData("01012345678", true)]
    [InlineData("01112345678", true)]
    [InlineData("01212345678", true)]
    [InlineData("01512345678", true)]
    [InlineData("01312345678", false)]
    [InlineData("0101234567", false)]
    [InlineData("021234567", false)]
    public void Accepts_only_egyptian_mobiles(string phone, bool valid)
    {
        Assert.Equal(valid, BookingValidation.IsValidPhone(phone));
    }

    [Fact]
    public void Requires_name_phone_and_consent()
    {
        var errors = BookingValidation.Validate(new CreateBookingRequest(DateTime.UtcNow, " ", "123", null, null, null, false));
        Assert.Contains("fullName", errors.Keys);
        Assert.Contains("phone", errors.Keys);
        Assert.Contains("consent", errors.Keys);
    }

    [Fact]
    public void Email_is_optional_but_must_be_valid_when_given()
    {
        var ok = new CreateBookingRequest(DateTime.UtcNow, "Mona", "01012345678", null, null, "en", true);
        Assert.Empty(BookingValidation.Validate(ok));
        Assert.Contains("email", BookingValidation.Validate(ok with { Email = "not-an-email" }).Keys);
    }

    [Fact]
    public void Dates_without_zone_are_treated_as_utc()
    {
        var unspecified = new DateTime(2027, 1, 3, 8, 0, 0, DateTimeKind.Unspecified);
        var result = BookingValidation.AsUtc(unspecified);
        Assert.Equal(DateTimeKind.Utc, result.Kind);
        Assert.Equal(unspecified.Ticks, result.Ticks);
    }
}
