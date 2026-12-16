using System.ComponentModel.DataAnnotations;

namespace OpsPortal.Api.Models;

/// <summary>One order by its two parts, never the joined key (data model, Identity).</summary>
public sealed record OrderKeyDto(
    [Required]
    [StringLength(20)]
    string Platform,

    [Required]
    [StringLength(64)]
    string PlatformOrderId
);
