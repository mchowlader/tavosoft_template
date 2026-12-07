using System.Reflection;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using TavoSoft.App;
using TavoSoft.App.Common.Notifications;
using TavoSoft.App.Common.Request;
using TavoSoft.App.Data;
using TavoSoft.App.Features.Audit;
using TavoSoft.Contracts;
using TavoSoft.Tests.Infrastructure;
using Xunit;

namespace TavoSoft.Tests.Architecture;

public sealed partial class ArchitectureBoundaryTests
{
    private static string FindSolutionRoot()
    {
        DirectoryInfo? current = new(AppContext.BaseDirectory);
        while (current is not null)
        {
            if (File.Exists(Path.Combine(current.FullName, "TavoSoft.slnx")))
            {
                return current.FullName;
            }

            current = current.Parent;
        }

        throw new InvalidOperationException("Could not locate TavoSoft.slnx from test output directory.");
    }

    private static (List<string> ProjectRefs, List<string> PackageRefs) ReadProjectReferences(string relativeCsprojPath)
    {
        string fullPath = Path.Combine(FindSolutionRoot(), relativeCsprojPath);
        XDocument doc = XDocument.Load(fullPath);

        List<string> projectRefs = doc
            .Descendants("ProjectReference")
            .Select(e => e.Attribute("Include")?.Value ?? string.Empty)
            .ToList();

        List<string> packageRefs = doc
            .Descendants("PackageReference")
            .Select(e => e.Attribute("Include")?.Value ?? string.Empty)
            .ToList();

        return (projectRefs, packageRefs);
    }

    private static IEnumerable<string> EnumerateSourceCsFiles(string? relativeSubfolder = null)
    {
        string root = relativeSubfolder is null
            ? Path.Combine(FindSolutionRoot(), "src")
            : Path.Combine(FindSolutionRoot(), "src", relativeSubfolder);

        if (!Directory.Exists(root))
        {
            return [];
        }

        return Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories)
            .Where(p => !p.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase)
                     && !p.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase));
    }

    [GeneratedRegex(@"(FromSqlRaw|ExecuteSqlRaw|SqlQueryRaw)\s*\(\s*(\$@?""|\$""""""|string\.Format\s*\(|[^""]*""[^""]*""\s*\+)", RegexOptions.Compiled)]
    private static partial Regex UnsafeRawSqlRegex();

    [GeneratedRegex(@"<script(?![^>]*\bsrc\s*=)[^>]*>", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex InlineScriptTagRegex();

    [GeneratedRegex(@"\s(on[a-z]+\s*=|style\s*=|hx-on:[a-z0-9:-]+\s*=)", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex UnsafeRazorAttributeRegex();

    [GeneratedRegex(@"<form\b[^>]*\bmethod\s*=\s*[""']post[""'][^>]*>([\s\S]*?)</form>", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex PostFormBlockRegex();

    [GeneratedRegex(@"\b(?:bg|text|border|ring|from|to|via|accent)-(?:blue|indigo|purple|violet|sky|fuchsia|pink)-\d+\b", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex BannedAiColorUtilityRegex();

    [GeneratedRegex(@"\brounded-(?:2xl|3xl)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex BannedBloatedRadiusRegex();

    [GeneratedRegex(@"<svg\b", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex InlineSvgTagRegex();

    [GeneratedRegex(@"[\u2600-\u27BF]|[\uD83C-\uDBFF][\uDC00-\uDFFF]", RegexOptions.Compiled)]
    private static partial Regex EmojiCharacterRegex();

    [Fact]
    public void Contracts_MustStayPure_ZeroDependencyOnAppEfCoreNpgsqlOrAspNetCore()
    {
        (List<string> projectRefs, List<string> packageRefs) = ReadProjectReferences(Path.Combine("src", "Contracts", "Contracts.csproj"));

        Assert.Empty(projectRefs);
        Assert.DoesNotContain(packageRefs, p => p.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(packageRefs, p => p.StartsWith("Npgsql", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(packageRefs, p => p.StartsWith("Microsoft.AspNetCore", StringComparison.OrdinalIgnoreCase));

        string[] referencedAssemblyNames = typeof(ContractsAssembly).Assembly
            .GetReferencedAssemblies()
            .Select(a => a.Name ?? string.Empty)
            .ToArray();

        Assert.DoesNotContain(referencedAssemblyNames, n => n.Equals("TavoSoft.App", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(referencedAssemblyNames, n => n.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(referencedAssemblyNames, n => n.StartsWith("Npgsql", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(referencedAssemblyNames, n => n.StartsWith("Microsoft.AspNetCore", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void App_MustReferenceContractsOnly()
    {
        (List<string> projectRefs, _) = ReadProjectReferences(Path.Combine("src", "App", "App.csproj"));

        Assert.Single(projectRefs);
        Assert.Contains(projectRefs, r => r.EndsWith("Contracts.csproj", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void CommonAndData_MustNeverReferenceFeatures()
    {
        IEnumerable<string> sharedFiles = EnumerateSourceCsFiles(Path.Combine("App", "Common"))
            .Concat(EnumerateSourceCsFiles(Path.Combine("App", "Data")));

        foreach (string file in sharedFiles)
        {
            string content = File.ReadAllText(file);
            Assert.DoesNotContain("TavoSoft.App.Features", content, StringComparison.Ordinal);
            Assert.DoesNotContain("TavoSoft.App.Controllers", content, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void App_MustUseMvcControllers_NoRazorPageModelsAllowed()
    {
        Type[] pageModels = typeof(AppAssembly).Assembly
            .GetTypes()
            .Where(t => t is { IsClass: true, IsAbstract: false } && typeof(PageModel).IsAssignableFrom(t))
            .ToArray();

        Assert.Empty(pageModels);

        string appRoot = Path.Combine(FindSolutionRoot(), "src", "App");
        string[] razorPageCodeBehindFiles = Directory.EnumerateFiles(appRoot, "*.cshtml.cs", SearchOption.AllDirectories)
            .Where(p => !p.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase)
                     && !p.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase))
            .ToArray();

        Assert.Empty(razorPageCodeBehindFiles);

        string[] controllerNames = typeof(AppAssembly).Assembly
            .GetTypes()
            .Where(t => t is { IsClass: true, IsAbstract: false } && typeof(Controller).IsAssignableFrom(t))
            .Select(t => t.Name)
            .ToArray();

        Assert.Contains("AuthController", controllerNames);
        Assert.Contains("AccountController", controllerNames);
        Assert.Contains("AdminController", controllerNames);
        Assert.Contains("StaffController", controllerNames);
        Assert.Contains("RolesController", controllerNames);
        Assert.Contains("AuditController", controllerNames);
        Assert.Contains("CategoriesController", controllerNames);

        string featuresRoot = Path.Combine(FindSolutionRoot(), "src", "App", "Features");
        string[] featureViews = Directory.EnumerateFiles(featuresRoot, "*.cshtml", SearchOption.AllDirectories)
            .ToArray();

        Assert.Empty(featureViews);
    }

    [Fact]
    public void Controllers_MustHaveZeroBusinessOrDataDependencies()
    {
        Type[] controllers = typeof(AppAssembly).Assembly
            .GetTypes()
            .Where(t => t is { IsClass: true, IsAbstract: false } && typeof(ControllerBase).IsAssignableFrom(t))
            .ToArray();

        Assert.NotEmpty(controllers);

        const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

        foreach (Type controller in controllers)
        {
            Assert.Equal("TavoSoft.App.Controllers", controller.Namespace);

            IEnumerable<Type> referencedTypes = controller.GetConstructors(flags).SelectMany(c => c.GetParameters()).Select(p => p.ParameterType)
                .Concat(controller.GetFields(flags).Select(f => f.FieldType))
                .Concat(controller.GetProperties(flags).Select(p => p.PropertyType))
                .Concat(controller.GetMethods(flags).SelectMany(m => m.GetParameters()).Select(p => p.ParameterType));

            foreach (Type type in referencedTypes)
            {
                Assert.False(
                    IsForbiddenControllerDependency(type),
                    $"Controller '{controller.Name}' must remain a thin HTTP transport adapter and MUST NOT reference '{type.Name}'.");
            }
        }

        string controllersRoot = Path.Combine(FindSolutionRoot(), "src", "App", "Controllers");
        string[] controllerFiles = Directory.EnumerateFiles(controllersRoot, "*Controller.cs", SearchOption.AllDirectories)
            .ToArray();

        Assert.NotEmpty(controllerFiles);
        foreach (string file in controllerFiles)
        {
            string content = File.ReadAllText(file);
            Assert.DoesNotContain("DtoValidator", content, StringComparison.Ordinal);
        }
    }

    private static bool IsForbiddenControllerDependency(Type type)
    {
        if (typeof(DbContext).IsAssignableFrom(type) || type.Name.EndsWith("DbContext", StringComparison.Ordinal))
        {
            return true;
        }

        if (type.IsGenericType)
        {
            Type genericDef = type.GetGenericTypeDefinition();
            if (genericDef == typeof(UserManager<>)
                || genericDef == typeof(RoleManager<>)
                || genericDef == typeof(SignInManager<>))
            {
                return true;
            }
        }

        return type == typeof(TransactionRunner)
               || type == typeof(IAuditWriter)
               || type == typeof(IEmailSender)
               || type == typeof(ISmsSender)
               || type == typeof(IRequestContext);
    }

    [Fact]
    public void Handlers_MustNeverDependOnHttpContext()
    {
        Type[] handlers = typeof(AppAssembly).Assembly
            .GetTypes()
            .Where(t => t is { IsClass: true, IsAbstract: false } && t.Name.EndsWith("Handler", StringComparison.Ordinal))
            .Where(t => !string.Equals(t.Namespace, "TavoSoft.App.Common.Errors", StringComparison.Ordinal))
            .ToArray();

        const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

        foreach (Type handler in handlers)
        {
            IEnumerable<Type> referencedTypes = handler.GetConstructors(flags).SelectMany(c => c.GetParameters()).Select(p => p.ParameterType)
                .Concat(handler.GetFields(flags).Select(f => f.FieldType))
                .Concat(handler.GetProperties(flags).Select(p => p.PropertyType))
                .Concat(handler.GetMethods(flags).SelectMany(m => m.GetParameters()).Select(p => p.ParameterType));

            Assert.DoesNotContain(
                referencedTypes,
                pt => pt == typeof(HttpContext) || pt == typeof(IHttpContextAccessor));
        }
    }

    [Fact]
    public void SourceFiles_MustNeverReadXForwardedForOrCfConnectingIpDirectly()
    {
        foreach (string file in EnumerateSourceCsFiles())
        {
            string content = File.ReadAllText(file);
            Assert.DoesNotContain("X-Forwarded-For", content, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("CF-Connecting-IP", content, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void ForwardedHeadersSetup_MustNeverClearTrustLists()
    {
        string path = Path.Combine(FindSolutionRoot(), "src", "App", "Common", "Security", "ForwardedHeadersExtensions.cs");
        string content = File.ReadAllText(path);

        Assert.DoesNotContain("KnownProxies.Clear", content, StringComparison.Ordinal);
        Assert.DoesNotContain("KnownIPNetworks.Clear", content, StringComparison.Ordinal);
        Assert.DoesNotContain("KnownNetworks.Clear", content, StringComparison.Ordinal);
    }

    [Fact]
    public void SourceFiles_MustNeverUseUnsafeRawSql()
    {
        foreach (string file in EnumerateSourceCsFiles())
        {
            string content = File.ReadAllText(file);
            Assert.False(
                UnsafeRawSqlRegex().IsMatch(content),
                $"Potential string-built raw SQL detected in {file}.");
        }
    }

    [Fact]
    public void DirectoryBuildProps_EnforcesStrictCompilerAndAnalyzerGates()
    {
        string path = Path.Combine(FindSolutionRoot(), "Directory.Build.props");
        XDocument doc = XDocument.Load(path);

        Assert.Equal("enable", doc.Descendants("Nullable").FirstOrDefault()?.Value);
        Assert.Equal("enable", doc.Descendants("ImplicitUsings").FirstOrDefault()?.Value);
        Assert.Equal("true", doc.Descendants("TreatWarningsAsErrors").FirstOrDefault()?.Value);
        Assert.Equal("true", doc.Descendants("EnforceCodeStyleInBuild").FirstOrDefault()?.Value);
        Assert.Equal("latest", doc.Descendants("AnalysisLevel").FirstOrDefault()?.Value);
    }

    [Fact]
    public void DirectoryPackagesProps_EnforcesCentralExactPinnedVersions()
    {
        string path = Path.Combine(FindSolutionRoot(), "Directory.Packages.props");
        XDocument doc = XDocument.Load(path);

        Assert.Equal("true", doc.Descendants("ManagePackageVersionsCentrally").FirstOrDefault()?.Value);

        List<string> versions = doc
            .Descendants("PackageVersion")
            .Select(e => e.Attribute("Version")?.Value ?? string.Empty)
            .ToList();

        Assert.NotEmpty(versions);
        Assert.All(versions, v =>
        {
            Assert.False(string.IsNullOrWhiteSpace(v));
            Assert.DoesNotContain("*", v, StringComparison.Ordinal);
            Assert.DoesNotContain("[", v, StringComparison.Ordinal);
        });
    }

    [Fact]
    public void RazorViews_MustNeverUseInlineScriptsInlineStylesOrUnsafeHtmxAttributes()
    {
        string appRoot = Path.Combine(FindSolutionRoot(), "src", "App");
        string[] cshtmlFiles = Directory.EnumerateFiles(appRoot, "*.cshtml", SearchOption.AllDirectories)
            .Where(p => !p.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase)
                     && !p.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase))
            .ToArray();

        Assert.NotEmpty(cshtmlFiles);

        foreach (string file in cshtmlFiles)
        {
            string content = File.ReadAllText(file);
            Assert.False(
                InlineScriptTagRegex().IsMatch(content),
                $"Inline <script> tag detected in {file}. Only external <script src=\"...\"> files are permitted under strict CSP.");
            Assert.False(
                UnsafeRazorAttributeRegex().IsMatch(content),
                $"Inline event handler, style attribute, or hx-on:* attribute detected in {file}.");
            Assert.DoesNotContain("javascript:", content, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("asp-validation-summary", content, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void RazorViews_MustEnforceTavoSoftAntiSlopDesignStandard()
    {
        string appRoot = Path.Combine(FindSolutionRoot(), "src", "App");
        string viewsRoot = Path.Combine(appRoot, "Views");
        string[] cshtmlFiles = Directory.EnumerateFiles(appRoot, "*.cshtml", SearchOption.AllDirectories)
            .Where(p => !p.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase)
                     && !p.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase))
            .ToArray();

        Assert.NotEmpty(cshtmlFiles);

        foreach (string file in cshtmlFiles)
        {
            string content = File.ReadAllText(file);

            Assert.False(
                BannedAiColorUtilityRegex().IsMatch(content),
                $"Banned default AI blue/purple/sky utility class detected in {file}. Use --ts-* tokens or .ts-link / .ts-checkbox instead.");

            Assert.False(
                BannedBloatedRadiusRegex().IsMatch(content),
                $"Banned bloated radius (rounded-2xl/3xl) detected in {file}. Use rounded-lg or rounded-md per docs/DESIGN_SYSTEM.md.");

            Assert.False(
                EmojiCharacterRegex().IsMatch(content),
                $"Unicode emoji character detected in {file}. Use <partial name=\"_Icon\" /> monochrome SVG icons only.");

            if (file.StartsWith(viewsRoot, StringComparison.OrdinalIgnoreCase))
            {
                Assert.False(
                    InlineSvgTagRegex().IsMatch(content),
                    $"Raw <svg> detected in View {file}. Render icons via <partial name=\"_Icon\" /> from Common/Ui/_Icon.cshtml.");
            }
        }
    }

    [Fact]
    public void RazorViews_PostForms_MustIncludeExplicitAntiForgeryToken()
    {
        string appRoot = Path.Combine(FindSolutionRoot(), "src", "App");
        string[] cshtmlFiles = Directory.EnumerateFiles(appRoot, "*.cshtml", SearchOption.AllDirectories)
            .Where(p => !p.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase)
                     && !p.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase))
            .ToArray();

        Assert.NotEmpty(cshtmlFiles);

        int inspectedPostForms = 0;
        foreach (string file in cshtmlFiles)
        {
            string content = File.ReadAllText(file);
            foreach (Match match in PostFormBlockRegex().Matches(content))
            {
                inspectedPostForms++;
                Assert.Contains("@Html.AntiForgeryToken()", match.Value, StringComparison.Ordinal);
            }
        }

        Assert.True(inspectedPostForms > 0, "Expected at least one POST form in Razor views.");
    }

    [Fact]
    public void PlatformSetup_MustRegisterGlobalAutoValidateAntiforgeryToken()
    {
        using AppTestFactory factory = new("Host=127.0.0.1;Port=1;Database=unused");
        MvcOptions mvcOptions = factory.Services.GetRequiredService<IOptions<MvcOptions>>().Value;

        Assert.Contains(
            mvcOptions.Filters,
            filter => filter is AutoValidateAntiforgeryTokenAttribute);
    }

    [Fact]
    public void ClientScripts_MustNeverStoreTokensInWebStorageOrUseEval()
    {
        string jsRoot = Path.Combine(FindSolutionRoot(), "src", "App", "wwwroot", "js");
        if (!Directory.Exists(jsRoot))
        {
            return;
        }

        string[] customJsFiles = Directory.EnumerateFiles(jsRoot, "*.js", SearchOption.AllDirectories)
            .Where(p => !Path.GetFileName(p).Equals("htmx.min.js", StringComparison.OrdinalIgnoreCase))
            .ToArray();

        Assert.NotEmpty(customJsFiles);

        foreach (string file in customJsFiles)
        {
            string content = File.ReadAllText(file);
            Assert.DoesNotContain("localStorage", content, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("sessionStorage", content, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("eval(", content, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("new Function(", content, StringComparison.OrdinalIgnoreCase);
        }
    }
}
