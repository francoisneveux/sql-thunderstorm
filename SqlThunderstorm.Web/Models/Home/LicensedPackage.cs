namespace SqlThunderstorm.Web.Models.Home;

public class LicensedPackage
{
    public required string Name { get; init; }

    public required string Version { get; init; }

    public required string License { get; init; }
}