using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;

namespace AutoCore;

/// <summary>
/// Represents coverage metrics (Lines, Branches, and Methods) for a single tested assembly.
/// </summary>
public sealed record AssemblyCoverageMetrics(
    string AssemblyName,
    double ActualLineCoverage,
    double ActualBranchCoverage,
    double ActualMethodCoverage,
    double MinimumCoverage = CoverageQualityGate.DefaultMinimumCoverage)
{
    /// <summary>Whether the assembly's line coverage meets the minimum threshold.</summary>
    public bool IsLineCoveragePassed => CoverageQualityGate.IsMetricPassed(ActualLineCoverage, MinimumCoverage);

    /// <summary>Whether the assembly's branch coverage meets the minimum threshold.</summary>
    public bool IsBranchCoveragePassed => CoverageQualityGate.IsMetricPassed(ActualBranchCoverage, MinimumCoverage);

    /// <summary>Whether the assembly's method coverage meets the minimum threshold.</summary>
    public bool IsMethodCoveragePassed => CoverageQualityGate.IsMetricPassed(ActualMethodCoverage, MinimumCoverage);

    /// <summary>Whether all 3 metrics (Lines, Branches, and Methods) meet the minimum threshold for this assembly.</summary>
    public bool IsPassed => IsLineCoveragePassed && IsBranchCoveragePassed && IsMethodCoveragePassed;

    /// <summary>Returns <c>"PASS"</c> when <see cref="IsPassed"/> is <c>true</c>; otherwise <c>"FAIL"</c>.</summary>
    public string StatusText => IsPassed ? "PASS" : "FAIL";
}

/// <summary>
/// Represents the result of evaluating code coverage (Lines, Branches, Methods, and Per-Assembly Breakdown)
/// against the mandatory quality gate threshold.
/// </summary>
public sealed record CoverageQualityGateResult(
    double ActualLineCoverage,
    double MinimumLineCoverage,
    bool IsPassed,
    double ActualBranchCoverage = 100.0,
    double ActualMethodCoverage = 100.0,
    double MinimumBranchCoverage = CoverageQualityGate.DefaultMinimumCoverage,
    double MinimumMethodCoverage = CoverageQualityGate.DefaultMinimumCoverage,
    IReadOnlyList<AssemblyCoverageMetrics>? Assemblies = null)
{
    /// <summary>Whether overall line coverage satisfies <see cref="MinimumLineCoverage"/>.</summary>
    public bool IsLineCoveragePassed => CoverageQualityGate.IsMetricPassed(ActualLineCoverage, MinimumLineCoverage);

    /// <summary>Whether overall branch coverage satisfies <see cref="MinimumBranchCoverage"/>.</summary>
    public bool IsBranchCoveragePassed => CoverageQualityGate.IsMetricPassed(ActualBranchCoverage, MinimumBranchCoverage);

    /// <summary>Whether overall method coverage satisfies <see cref="MinimumMethodCoverage"/>.</summary>
    public bool IsMethodCoveragePassed => CoverageQualityGate.IsMetricPassed(ActualMethodCoverage, MinimumMethodCoverage);

    /// <summary>Whether every evaluated assembly satisfies the minimum threshold across Lines, Branches, and Methods.</summary>
    public bool AreAllAssembliesPassed => Assemblies == null || Assemblies.All(a => a.IsPassed);

    /// <summary>Returns <c>"PASS"</c> when <see cref="IsPassed"/> is <c>true</c>; otherwise <c>"FAIL"</c>.</summary>
    public string StatusText => IsPassed ? "PASS" : "FAIL";
}

/// <summary>
/// Evaluates line, branch, and method coverage (both overall and per assembly) against the mandatory
/// quality gate policy (minimum 85% coverage) without rounding values below the threshold upward.
/// </summary>
public static class CoverageQualityGate
{
    /// <summary>Default mandatory minimum coverage percentage (<c>85.0</c>) for Lines, Branches, and Methods.</summary>
    public const double DefaultMinimumCoverage = 85.0;

    /// <summary>Default mandatory minimum line coverage percentage (<c>85.0</c>).</summary>
    public const double DefaultMinimumLineCoverage = DefaultMinimumCoverage;

    /// <summary>Default mandatory minimum branch coverage percentage (<c>85.0</c>).</summary>
    public const double DefaultMinimumBranchCoverage = DefaultMinimumCoverage;

    /// <summary>Default mandatory minimum method coverage percentage (<c>85.0</c>).</summary>
    public const double DefaultMinimumMethodCoverage = DefaultMinimumCoverage;

    /// <summary>Environment variable name used in CI and local scripts (<c>MIN_LINE_COVERAGE</c>).</summary>
    public const string EnvironmentVariableName = "MIN_LINE_COVERAGE";

    /// <summary>Environment variable name for branch coverage threshold (<c>MIN_BRANCH_COVERAGE</c>).</summary>
    public const string BranchEnvironmentVariableName = "MIN_BRANCH_COVERAGE";

    /// <summary>Environment variable name for method coverage threshold (<c>MIN_METHOD_COVERAGE</c>).</summary>
    public const string MethodEnvironmentVariableName = "MIN_METHOD_COVERAGE";

    /// <summary>
    /// Checks whether a single metric satisfies the minimum percentage without rounding up.
    /// </summary>
    public static bool IsMetricPassed(double actualPercent, double minimumPercent = DefaultMinimumCoverage)
    {
        if (double.IsNaN(actualPercent) || double.IsInfinity(actualPercent) || actualPercent < 0.0)
        {
            return false;
        }

        if (double.IsNaN(minimumPercent) || double.IsInfinity(minimumPercent) || minimumPercent < 0.0)
        {
            return false;
        }

        return actualPercent >= minimumPercent;
    }

    /// <summary>
    /// Truncates a percentage to at most 2 decimal places without rounding values below the threshold upward.
    /// </summary>
    public static double TruncateToTwoDecimals(double percent)
    {
        if (double.IsNaN(percent) || double.IsInfinity(percent) || percent < 0.0)
        {
            return 0.0;
        }

        return Math.Floor((percent + 1e-9) * 100.0) / 100.0;
    }

    /// <summary>
    /// Evaluates whether <paramref name="actualLineCoveragePercent"/> satisfies <paramref name="minimumLineCoveragePercent"/>.
    /// Never rounds a value below the threshold upward (e.g., <c>84.99</c> fails against <c>85.00</c>).
    /// </summary>
    public static CoverageQualityGateResult Evaluate(
        double actualLineCoveragePercent,
        double minimumLineCoveragePercent = DefaultMinimumLineCoverage)
    {
        double normalized = NormalizeMetric(actualLineCoveragePercent);
        bool isPassed = IsMetricPassed(actualLineCoveragePercent, minimumLineCoveragePercent);
        return new CoverageQualityGateResult(
            ActualLineCoverage: normalized,
            MinimumLineCoverage: minimumLineCoveragePercent,
            IsPassed: isPassed,
            ActualBranchCoverage: normalized,
            ActualMethodCoverage: normalized,
            MinimumBranchCoverage: minimumLineCoveragePercent,
            MinimumMethodCoverage: minimumLineCoveragePercent);
    }

    /// <summary>
    /// Evaluates overall Line, Branch, and Method coverage as well as optional per-assembly metrics
    /// against the mandatory minimum threshold (<c>85%</c> by default).
    /// </summary>
    public static CoverageQualityGateResult EvaluateAll(
        double actualLineCoveragePercent,
        double actualBranchCoveragePercent,
        double actualMethodCoveragePercent,
        double minimumCoveragePercent = DefaultMinimumCoverage,
        IReadOnlyList<AssemblyCoverageMetrics>? assemblies = null)
    {
        double normLine = NormalizeMetric(actualLineCoveragePercent);
        double normBranch = NormalizeMetric(actualBranchCoveragePercent);
        double normMethod = NormalizeMetric(actualMethodCoveragePercent);

        bool lineOk = IsMetricPassed(actualLineCoveragePercent, minimumCoveragePercent);
        bool branchOk = IsMetricPassed(actualBranchCoveragePercent, minimumCoveragePercent);
        bool methodOk = IsMetricPassed(actualMethodCoveragePercent, minimumCoveragePercent);
        bool assembliesOk = assemblies == null || assemblies.All(a => a.IsPassed);

        bool allPassed = lineOk && branchOk && methodOk && assembliesOk;

        return new CoverageQualityGateResult(
            ActualLineCoverage: normLine,
            MinimumLineCoverage: minimumCoveragePercent,
            IsPassed: allPassed,
            ActualBranchCoverage: normBranch,
            ActualMethodCoverage: normMethod,
            MinimumBranchCoverage: minimumCoveragePercent,
            MinimumMethodCoverage: minimumCoveragePercent,
            Assemblies: assemblies);
    }

    /// <summary>
    /// Evaluates a Cobertura <c>line-rate</c> ratio (<c>0.0</c> to <c>1.0</c>) against the minimum threshold.
    /// </summary>
    public static CoverageQualityGateResult EvaluateFromLineRate(
        double lineRateZeroToOne,
        double minimumLineCoveragePercent = DefaultMinimumLineCoverage)
    {
        double percent = lineRateZeroToOne * 100.0;
        return Evaluate(percent, minimumLineCoveragePercent);
    }

    /// <summary>
    /// Parses the <c>line-rate</c> and <c>branch-rate</c> attributes from Cobertura XML content and evaluates against the quality gate.
    /// </summary>
    public static CoverageQualityGateResult EvaluateCoberturaXml(
        string coberturaXmlContent,
        double minimumCoveragePercent = DefaultMinimumCoverage)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(coberturaXmlContent);

        var doc = XDocument.Parse(coberturaXmlContent);
        var lineRateAttr = doc.Root?.Attribute("line-rate")?.Value;
        if (string.IsNullOrWhiteSpace(lineRateAttr) ||
            !double.TryParse(lineRateAttr, NumberStyles.Float, CultureInfo.InvariantCulture, out double lineRate))
        {
            throw new FormatException("Cobertura XML root element does not contain a valid numeric 'line-rate' attribute.");
        }

        double linePct = lineRate * 100.0;
        double branchPct = 100.0;
        var branchRateAttr = doc.Root?.Attribute("branch-rate")?.Value;
        if (!string.IsNullOrWhiteSpace(branchRateAttr) &&
            double.TryParse(branchRateAttr, NumberStyles.Float, CultureInfo.InvariantCulture, out double branchRate))
        {
            branchPct = branchRate * 100.0;
        }

        return EvaluateAll(linePct, branchPct, linePct, minimumCoveragePercent);
    }

    /// <summary>
    /// Parses ReportGenerator <c>Summary.json</c> content and evaluates overall and per-assembly
    /// Line, Branch, and Method coverage against the mandatory quality gate.
    /// </summary>
    public static CoverageQualityGateResult EvaluateSummaryJson(
        string summaryJsonContent,
        double minimumCoveragePercent = DefaultMinimumCoverage)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(summaryJsonContent);

        using var doc = JsonDocument.Parse(summaryJsonContent);
        var root = doc.RootElement;

        if (!root.TryGetProperty("summary", out var summaryElem))
        {
            throw new FormatException("Summary.json does not contain a 'summary' property.");
        }

        double overallLine = ComputeExactPercentage(summaryElem, "coveredlines", "coverablelines", "linecoverage");
        double overallBranch = ComputeExactPercentage(summaryElem, "coveredbranches", "totalbranches", "branchcoverage");
        double overallMethod = ComputeExactPercentage(summaryElem, "coveredmethods", "totalmethods", "methodcoverage");

        var assemblies = new List<AssemblyCoverageMetrics>();
        if (root.TryGetProperty("coverage", out var coverageElem) &&
            coverageElem.TryGetProperty("assemblies", out var asmArray) &&
            asmArray.ValueKind == JsonValueKind.Array)
        {
            foreach (var asm in asmArray.EnumerateArray())
            {
                string name = asm.TryGetProperty("name", out var nameProp) ? nameProp.GetString() ?? "Unknown" : "Unknown";
                double asmLine = ComputeExactPercentage(asm, "coveredlines", "coverablelines", "coverage");
                double asmBranch = ComputeExactPercentage(asm, "coveredbranches", "totalbranches", "branchcoverage");
                double asmMethod = ComputeExactPercentage(asm, "coveredmethods", "totalmethods", "methodcoverage");

                assemblies.Add(new AssemblyCoverageMetrics(name, asmLine, asmBranch, asmMethod, minimumCoveragePercent));
            }
        }

        return EvaluateAll(overallLine, overallBranch, overallMethod, minimumCoveragePercent, assemblies);
    }

    /// <summary>
    /// Formats the <c>### Coverage Quality Gate</c> Markdown section for GitHub Step Summary.
    /// </summary>
    public static string FormatMarkdownSummary(CoverageQualityGateResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        string lineActual = FormatPercent(result.ActualLineCoverage);
        string branchActual = FormatPercent(result.ActualBranchCoverage);
        string methodActual = FormatPercent(result.ActualMethodCoverage);
        string lineMin = result.MinimumLineCoverage.ToString("0.##", CultureInfo.InvariantCulture) + "%";
        string branchMin = result.MinimumBranchCoverage.ToString("0.##", CultureInfo.InvariantCulture) + "%";
        string methodMin = result.MinimumMethodCoverage.ToString("0.##", CultureInfo.InvariantCulture) + "%";

        var sb = new StringBuilder();
        sb.AppendLine("### Coverage Quality Gate");
        sb.AppendLine();
        sb.AppendLine("| Metric | Actual | Minimum | Status |");
        sb.AppendLine("| :--- | ---: | ---: | :--- |");
        sb.AppendLine($"| Line Coverage | {lineActual} | {lineMin} | {(result.IsLineCoveragePassed ? "PASS" : "FAIL")} |");
        sb.AppendLine($"| Branch Coverage | {branchActual} | {branchMin} | {(result.IsBranchCoveragePassed ? "PASS" : "FAIL")} |");
        sb.AppendLine($"| Method Coverage | {methodActual} | {methodMin} | {(result.IsMethodCoveragePassed ? "PASS" : "FAIL")} |");

        if (result.Assemblies is { Count: > 0 })
        {
            sb.AppendLine();
            sb.AppendLine("#### Assembly Coverage Quality Gate");
            sb.AppendLine();
            sb.AppendLine("| Assembly | Line Coverage | Branch Coverage | Method Coverage | Minimum | Status |");
            sb.AppendLine("| :--- | ---: | ---: | ---: | ---: | :--- |");
            foreach (var asm in result.Assemblies)
            {
                string aLine = FormatPercent(asm.ActualLineCoverage);
                string aBranch = FormatPercent(asm.ActualBranchCoverage);
                string aMethod = FormatPercent(asm.ActualMethodCoverage);
                string aMin = asm.MinimumCoverage.ToString("0.##", CultureInfo.InvariantCulture) + "%";
                sb.AppendLine($"| **{asm.AssemblyName}** | {aLine} | {aBranch} | {aMethod} | {aMin} | {asm.StatusText} |");
            }
        }

        return sb.ToString();
    }

    private static double NormalizeMetric(double value) =>
        double.IsNaN(value) || double.IsInfinity(value) || value < 0.0 ? 0.0 : value;

    private static string FormatPercent(double value) =>
        TruncateToTwoDecimals(value).ToString("0.##", CultureInfo.InvariantCulture) + "%";

    private static double ComputeExactPercentage(JsonElement element, string coveredProp, string totalProp, string fallbackPctProp)
    {
        if (element.TryGetProperty(coveredProp, out var covElem) &&
            element.TryGetProperty(totalProp, out var totElem) &&
            covElem.ValueKind == JsonValueKind.Number &&
            totElem.ValueKind == JsonValueKind.Number)
        {
            long covered = covElem.GetInt64();
            long total = totElem.GetInt64();
            if (total > 0)
            {
                return (covered / (double)total) * 100.0;
            }
        }

        if (element.TryGetProperty(fallbackPctProp, out var pctElem) && pctElem.ValueKind == JsonValueKind.Number)
        {
            return pctElem.GetDouble();
        }

        return 100.0;
    }
}
