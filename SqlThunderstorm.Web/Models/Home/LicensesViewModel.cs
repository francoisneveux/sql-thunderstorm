namespace SqlThunderstorm.Web.Models.Home;

public class LicensesViewModel
{
    /// <summary>NuGet packages, then client-side libraries.</summary>
    public required IReadOnlyList<LicensedPackage> Libraries { get; init; }
}