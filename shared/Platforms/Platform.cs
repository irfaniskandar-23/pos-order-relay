using System.ComponentModel.DataAnnotations;

namespace Platforms;

/// <summary>The delivery platforms the relay takes orders from (ADR-0007).</summary>
public enum Platform
{
    [Display(Name = "Grab")]
    Grab,
}
