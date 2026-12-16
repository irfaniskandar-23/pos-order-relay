using System.ComponentModel.DataAnnotations;
using AdminApi;

namespace OpsPortal.Api.Models;

/// <summary>The orders an admin confirmed: one from the order panel, or a bulk selection's list (ADR-0014 §4).</summary>
public sealed class RerunOrdersRequestDto
{
    [Required]
    [MinLength(1)]
    [MaxLength(AdminRoutes.RerunBatchLimit)]
    public List<OrderKeyDto> Orders { get; set; } = [];
}
