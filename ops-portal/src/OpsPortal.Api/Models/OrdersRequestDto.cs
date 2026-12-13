using System.ComponentModel.DataAnnotations;
using OpsPortal.Api.Services;

namespace OpsPortal.Api.Models;

/// <summary>The filters in the page's URL (API contract, <c>GET /api/orders</c>). A bad value gives a 400.</summary>
public sealed class OrdersRequestDto : IValidatableObject
{
    public const string NotSetUp = "notSetUp";

    [EnumDataType(typeof(OrderPeriod))]
    public OrderPeriod Period { get; set; } = OrderPeriod.Today;

    public DateOnly? Date { get; set; }

    public string? Merchant { get; set; }

    public Guid? Store { get; set; }

    public string? Platform { get; set; }

    public string? PlatformStoreId { get; set; }

    public string[] Status { get; set; } = [];

    public string[] Cause { get; set; } = [];

    [StringLength(64)]
    public string? OrderId { get; set; }

    [Range(1, int.MaxValue)]
    public int Page { get; set; } = 1;

    [Range(1, 100)]
    public int PageSize { get; set; } = 25;

    public DateTimeOffset? CountedAt { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        bool merchantIsNumber = int.TryParse(Merchant, out _);
        bool merchantIsNotSetUp = Merchant == NotSetUp;

        if (Merchant is not null && !merchantIsNumber && !merchantIsNotSetUp)
        {
            yield return new ValidationResult("Merchant is a merchant number or notSetUp.", [nameof(Merchant)]);
        }

        if (Store is not null && !merchantIsNumber)
        {
            yield return new ValidationResult("Store needs its merchant.", [nameof(Store)]);
        }

        bool hasPlatform = Platform is not null;
        bool hasPlatformStoreId = PlatformStoreId is not null;
        if (hasPlatform != hasPlatformStoreId)
        {
            yield return new ValidationResult("Platform and platformStoreId go together.", [nameof(Platform), nameof(PlatformStoreId)]);
        }

        if (hasPlatform && !merchantIsNotSetUp)
        {
            yield return new ValidationResult("Platform and platformStoreId need merchant=notSetUp.", [nameof(Platform)]);
        }

        foreach (string status in Status)
        {
            if (!StatusGroups.IsKnown(status))
            {
                yield return new ValidationResult($"Unknown status '{status}'.", [nameof(Status)]);
            }
        }
    }
}
