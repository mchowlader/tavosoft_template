using System.ComponentModel.DataAnnotations;
using TavoSoft.Contracts.Common.Validation;
using Xunit;

namespace TavoSoft.Tests.Unit;

public sealed class DtoValidatorTests
{
    private sealed class AddressDto
    {
        [Required(ErrorMessage = "City is required.")]
        public string City { get; init; } = string.Empty;
    }

    private sealed class LineItemDto
    {
        [Range(1, 50, ErrorMessage = "Line qty must be 1..50.")]
        public int Qty { get; init; }
    }

    private sealed class SampleRequest : IValidatableObject
    {
        [Required(ErrorMessage = "Name is required.")]
        [StringLength(20, MinimumLength = 2, ErrorMessage = "Name must be 2 to 20 characters.")]
        public string Name { get; init; } = string.Empty;

        [Required(ErrorMessage = "Email is required.")]
        [EmailAddress(ErrorMessage = "Invalid email format.")]
        public string Email { get; init; } = string.Empty;

        [Range(1, 100, ErrorMessage = "Quantity must be between 1 and 100.")]
        public int Quantity { get; init; }

        public AddressDto? Address { get; init; }

        public List<LineItemDto> Items { get; init; } = [];

        public bool FailCrossField { get; init; }

        public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
        {
            if (FailCrossField)
            {
                yield return new ValidationResult("Cross-field check failed.", [nameof(Quantity)]);
            }
        }
    }

    [Fact]
    public void Validate_ValidDtoWithNestedObjects_ReturnsEmptyErrorDictionary()
    {
        SampleRequest dto = new()
        {
            Name = "TavoSoft User",
            Email = "user@example.com",
            Quantity = 10,
            Address = new AddressDto { City = "Dhaka" },
            Items = [new LineItemDto { Qty = 2 }]
        };

        IReadOnlyDictionary<string, string[]> errors = DtoValidator.Validate(dto);

        Assert.Empty(errors);
    }

    [Fact]
    public void Validate_InvalidDtoIncludingWhitespaceNestedAndCollections_ReturnsPerFieldErrors()
    {
        SampleRequest dto = new()
        {
            Name = "   ",
            Email = "not-an-email",
            Quantity = 0,
            Address = new AddressDto { City = "   " },
            Items = [new LineItemDto { Qty = 5 }, new LineItemDto { Qty = 0 }]
        };

        IReadOnlyDictionary<string, string[]> errors = DtoValidator.Validate(dto);

        Assert.Contains("Name is required.", errors[nameof(SampleRequest.Name)]);
        Assert.Contains("Invalid email format.", errors[nameof(SampleRequest.Email)]);
        Assert.Contains("Quantity must be between 1 and 100.", errors[nameof(SampleRequest.Quantity)]);
        Assert.Contains("City is required.", errors["Address.City"]);
        Assert.Contains("Line qty must be 1..50.", errors["Items[1].Qty"]);
    }

    [Fact]
    public void Validate_IValidatableObject_IsInvoked()
    {
        SampleRequest dto = new()
        {
            Name = "Valid Name",
            Email = "user@example.com",
            Quantity = 10,
            FailCrossField = true
        };

        IReadOnlyDictionary<string, string[]> errors = DtoValidator.Validate(dto);

        Assert.Contains("Cross-field check failed.", errors[nameof(SampleRequest.Quantity)]);
    }

    [Fact]
    public void Validate_NullInstance_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => DtoValidator.Validate(null!));
    }
}
