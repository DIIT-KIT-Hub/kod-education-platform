using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Domain;

namespace ODC.UnitTests.Platform.Shared;

/// <summary>
/// The taxpayer's registration number (РНОКПП) on an account card: ten digits with a check digit.
/// </summary>
public sealed class TaxNumberTests
{
    [Theory]
    [InlineData("1234567899")]
    [InlineData("2222222225")]
    [InlineData("3333333332")]
    [InlineData(" 1234567899 ")]
    public void A_number_with_its_check_digit_is_kept(string value)
    {
        Assert.Equal(value.Trim(), TaxNumber.Normalize(value));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void An_empty_value_is_no_number(string? value)
    {
        Assert.Null(TaxNumber.Normalize(value));
    }

    [Theory]
    [InlineData("12345", "РНОКПП має складатися з 10 цифр.")]
    [InlineData("12345678901", "РНОКПП має складатися з 10 цифр.")]
    [InlineData("12345678a9", "РНОКПП має складатися з 10 цифр.")]
    [InlineData("１２３４５６７８９９", "РНОКПП має складатися з 10 цифр.")]
    [InlineData("1234567890", "Неправильний РНОКПП: контрольна цифра не збігається.")]
    [InlineData("2222222222", "Неправильний РНОКПП: контрольна цифра не збігається.")]
    [InlineData("1234567989", "Неправильний РНОКПП: контрольна цифра не збігається.")]
    public void A_malformed_number_or_a_wrong_check_digit_is_refused(string value, string message)
    {
        Assert.Equal(message, Assert.Throws<DomainException>(() => TaxNumber.Normalize(value)).Message);
        Assert.False(TaxNumber.IsValid(value));
    }
}
