using AutoCore;
using Xunit;

namespace AutoSerialization.Tests;

public class CoverageQualityGateTests
{
    [Theory]
    [InlineData(0.0, false, "FAIL")]
    [InlineData(84.0, false, "FAIL")]
    [InlineData(84.99, false, "FAIL")]
    [InlineData(84.999, false, "FAIL")]
    [InlineData(85.00, true, "PASS")]
    [InlineData(85.01, true, "PASS")]
    [InlineData(95.5, true, "PASS")]
    [InlineData(100.0, true, "PASS")]
    public void Evaluate_EnforcesExact85PercentThreshold_WithoutRoundingUpFailures(
        double actualCoverage,
        bool expectedPass,
        string expectedStatus)
    {
        var result = CoverageQualityGate.Evaluate(actualCoverage);

        Assert.Equal(85.0, result.MinimumLineCoverage);
        Assert.Equal(expectedPass, result.IsPassed);
        Assert.Equal(expectedStatus, result.StatusText);
    }

    [Theory]
    [InlineData(85.0, 85.0, 85.0, true, "PASS")]
    [InlineData(84.99, 90.0, 95.0, false, "FAIL")]
    [InlineData(90.0, 84.99, 95.0, false, "FAIL")]
    [InlineData(90.0, 95.0, 84.99, false, "FAIL")]
    [InlineData(85.01, 85.01, 85.01, true, "PASS")]
    public void EvaluateAll_EnforcesLineBranchAndMethodThresholds(
        double linePct,
        double branchPct,
        double methodPct,
        bool expectedPass,
        string expectedStatus)
    {
        var result = CoverageQualityGate.EvaluateAll(linePct, branchPct, methodPct);

        Assert.Equal(expectedPass, result.IsPassed);
        Assert.Equal(expectedStatus, result.StatusText);
        Assert.Equal(linePct >= 85.0, result.IsLineCoveragePassed);
        Assert.Equal(branchPct >= 85.0, result.IsBranchCoveragePassed);
        Assert.Equal(methodPct >= 85.0, result.IsMethodCoveragePassed);
        Assert.True(result.AreAllAssembliesPassed);
    }

    [Fact]
    public void EvaluateAll_FailsWhenAnyTestedAssemblyIsBelow85PercentInAnyMetric()
    {
        var passingAssemblies = new[]
        {
            new AssemblyCoverageMetrics("AutoCore", 97.2, 86.9, 95.0),
            new AssemblyCoverageMetrics("AutoPackages", 86.0, 85.5, 88.0),
            new AssemblyCoverageMetrics("AutoPackages.Abstractions", 88.0, 86.0, 90.0),
            new AssemblyCoverageMetrics("AutoSerialization", 89.0, 87.0, 96.0)
        };

        var passResult = CoverageQualityGate.EvaluateAll(90.0, 87.0, 93.0, 85.0, passingAssemblies);
        Assert.True(passResult.IsPassed);
        Assert.True(passResult.AreAllAssembliesPassed);
        Assert.Equal("PASS", passResult.StatusText);

        var failingBranchAssembly = new[]
        {
            new AssemblyCoverageMetrics("AutoCore", 97.2, 86.9, 95.0),
            new AssemblyCoverageMetrics("AutoPackages", 86.0, 84.99, 88.0)
        };

        var failResult = CoverageQualityGate.EvaluateAll(90.0, 86.0, 91.0, 85.0, failingBranchAssembly);
        Assert.False(failResult.IsPassed);
        Assert.False(failResult.AreAllAssembliesPassed);
        Assert.Equal("FAIL", failResult.StatusText);
        Assert.False(failingBranchAssembly[1].IsBranchCoveragePassed);
        Assert.False(failingBranchAssembly[1].IsPassed);
        Assert.Equal("FAIL", failingBranchAssembly[1].StatusText);
    }

    [Fact]
    public void Evaluate_HandlesInvalidValuesSafely()
    {
        Assert.False(CoverageQualityGate.Evaluate(double.NaN).IsPassed);
        Assert.False(CoverageQualityGate.Evaluate(double.PositiveInfinity).IsPassed);
        Assert.False(CoverageQualityGate.Evaluate(-1.0).IsPassed);
        Assert.False(CoverageQualityGate.IsMetricPassed(90.0, double.NaN));
        Assert.False(CoverageQualityGate.IsMetricPassed(90.0, -5.0));
        Assert.Equal(0.0, CoverageQualityGate.TruncateToTwoDecimals(double.NaN));
        Assert.Equal(0.0, CoverageQualityGate.TruncateToTwoDecimals(-1.0));
        Assert.Equal(84.99, CoverageQualityGate.TruncateToTwoDecimals(84.999));
    }

    [Theory]
    [InlineData("<coverage line-rate=\"0.8499\" branch-rate=\"0.90\" />", false, "FAIL")]
    [InlineData("<coverage line-rate=\"0.90\" branch-rate=\"0.8499\" />", false, "FAIL")]
    [InlineData("<coverage line-rate=\"0.8500\" branch-rate=\"0.8500\" />", true, "PASS")]
    [InlineData("<coverage line-rate=\"0.8501\" />", true, "PASS")]
    public void EvaluateCoberturaXml_ParsesLineAndBranchRateAndEvaluatesThreshold(
        string coberturaXml,
        bool expectedPass,
        string expectedStatus)
    {
        var result = CoverageQualityGate.EvaluateCoberturaXml(coberturaXml);

        Assert.Equal(expectedPass, result.IsPassed);
        Assert.Equal(expectedStatus, result.StatusText);
    }

    [Fact]
    public void EvaluateCoberturaXml_InvalidXml_ThrowsException()
    {
        Assert.Throws<ArgumentException>(() => CoverageQualityGate.EvaluateCoberturaXml(""));
        Assert.Throws<FormatException>(() => CoverageQualityGate.EvaluateCoberturaXml("<coverage />"));
    }

    [Fact]
    public void EvaluateSummaryJson_ParsesOverallAndPerAssemblyCoverage()
    {
        const string passingJson = """
        {
          "summary": {
            "coveredlines": 860,
            "coverablelines": 1000,
            "linecoverage": 86.0,
            "coveredbranches": 850,
            "totalbranches": 1000,
            "branchcoverage": 85.0,
            "coveredmethods": 90,
            "totalmethods": 100,
            "methodcoverage": 90.0
          },
          "coverage": {
            "assemblies": [
              {
                "name": "AutoCore",
                "coveredlines": 90,
                "coverablelines": 100,
                "coverage": 90.0,
                "coveredbranches": 88,
                "totalbranches": 100,
                "branchcoverage": 88.0,
                "coveredmethods": 19,
                "totalmethods": 20,
                "methodcoverage": 95.0
              }
            ]
          }
        }
        """;

        var result = CoverageQualityGate.EvaluateSummaryJson(passingJson);
        Assert.True(result.IsPassed);
        Assert.NotNull(result.Assemblies);
        Assert.Single(result.Assemblies!);
        Assert.Equal("AutoCore", result.Assemblies![0].AssemblyName);
        Assert.True(result.Assemblies![0].IsPassed);

        const string fallbackJson = """
        {
          "summary": {
            "linecoverage": 86.0,
            "branchcoverage": 85.0
          }
        }
        """;
        var fallbackResult = CoverageQualityGate.EvaluateSummaryJson(fallbackJson);
        Assert.True(fallbackResult.IsPassed);

        Assert.Throws<ArgumentException>(() => CoverageQualityGate.EvaluateSummaryJson(""));
        Assert.Throws<FormatException>(() => CoverageQualityGate.EvaluateSummaryJson("{}"));
    }

    [Fact]
    public void FormatMarkdownSummary_RendersOverallAndPerAssemblyQualityGateTables()
    {
        var assemblies = new[]
        {
            new AssemblyCoverageMetrics("AutoCore", 97.2, 86.9, 95.0),
            new AssemblyCoverageMetrics("AutoPackages", 84.99, 85.0, 90.0)
        };
        var failResult = CoverageQualityGate.EvaluateAll(84.99, 85.0, 90.0, 85.0, assemblies);
        string failMd = CoverageQualityGate.FormatMarkdownSummary(failResult);
        Assert.Contains("### Coverage Quality Gate", failMd);
        Assert.Contains("| Line Coverage | 84.99% | 85% | FAIL |", failMd);
        Assert.Contains("| Branch Coverage | 85% | 85% | PASS |", failMd);
        Assert.Contains("| Method Coverage | 90% | 85% | PASS |", failMd);
        Assert.Contains("#### Assembly Coverage Quality Gate", failMd);
        Assert.Contains("| **AutoCore** | 97.2% | 86.9% | 95% | 85% | PASS |", failMd);
        Assert.Contains("| **AutoPackages** | 84.99% | 85% | 90% | 85% | FAIL |", failMd);
    }

    [Fact]
    public void BuildTestWorkflowAndScripts_DeclareMandatory85PercentQualityGateForLinesBranchesMethodsAndAssemblies()
    {
        string repoRoot = FindRepoRoot();
        string workflowPath = Path.Combine(repoRoot, ".github", "workflows", "build-test.yml");
        string psScriptPath = Path.Combine(repoRoot, "scripts", "build-test.ps1");
        string shScriptPath = Path.Combine(repoRoot, "scripts", "build-test.sh");

        string workflowContent = File.ReadAllText(workflowPath);
        Assert.Contains("MIN_LINE_COVERAGE: '85'", workflowContent);
        Assert.Contains("MIN_BRANCH_COVERAGE: '85'", workflowContent);
        Assert.Contains("MIN_METHOD_COVERAGE: '85'", workflowContent);
        Assert.Contains("### Coverage Quality Gate", workflowContent);
        Assert.Contains("Enforce Coverage Quality Gate", workflowContent);
        Assert.Contains("Line coverage below minimum threshold", workflowContent);
        Assert.Contains("Branch coverage below minimum threshold", workflowContent);
        Assert.Contains("Method coverage below minimum threshold", workflowContent);

        string psContent = File.ReadAllText(psScriptPath);
        Assert.Contains("MIN_LINE_COVERAGE", psContent);
        Assert.Contains("MIN_BRANCH_COVERAGE", psContent);
        Assert.Contains("MIN_METHOD_COVERAGE", psContent);
        Assert.Contains("Line coverage below minimum threshold", psContent);
        Assert.Contains("Branch coverage below minimum threshold", psContent);
        Assert.Contains("Method coverage below minimum threshold", psContent);

        string shContent = File.ReadAllText(shScriptPath);
        Assert.Contains("MIN_LINE_COVERAGE", shContent);
        Assert.Contains("MIN_BRANCH_COVERAGE", shContent);
        Assert.Contains("MIN_METHOD_COVERAGE", shContent);
        Assert.Contains("coverage below minimum threshold", shContent);
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "AutoMAUI.slnx")))
        {
            dir = dir.Parent;
        }
        return dir?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }
}
