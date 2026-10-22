namespace AutoSerialization;

/// <summary>
/// Unified service contract providing package validation, building, inspection, and safe extraction.
/// </summary>
public interface IAutomationPackageService :
    IAutomationPackageValidator,
    IAutomationPackageBuilder,
    IAutomationPackageReader,
    IAutomationPackageExtractor
{
}

