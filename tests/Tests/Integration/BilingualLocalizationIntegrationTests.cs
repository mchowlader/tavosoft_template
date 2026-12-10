using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.Testing;
using TavoSoft.Tests.Infrastructure;
using Xunit;

namespace TavoSoft.Tests.Integration;

[Trait("Category", "PostgresIntegration")]
public sealed partial class BilingualLocalizationIntegrationTests
{
    private const string StrongPassword = "T@voSoft!2026Alpha";

    [GeneratedRegex(@"<input[^>]*name=""__RequestVerificationToken""[^>]*value=""([^""]+)""", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex AntiforgeryInputRegex();

    [GeneratedRegex(@"<button\b[^>]*data-language-toggle=""true""[^>]*>([\s\S]*?)</button>", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex LanguageToggleButtonRegex();

    [Fact]
    public async Task SingleLanguageToggle_WorksForPublicNormalUserAndAdminUser_EnglishFirstThenBanglaAndBack()
    {
        RealPostgresFixture freshPostgres = new();
        await freshPostgres.InitializeAsync();
        try
        {
            await using AppTestFactory factory = new(freshPostgres);
            using HttpClient publicClient = CreateBrowserClient(factory, clientIp: "198.51.100.71", allowAutoRedirect: false);
            using HttpClient adminClient = CreateBrowserClient(factory, clientIp: "198.51.100.72", allowAutoRedirect: false);

            // 1. Even if browser sends Accept-Language: bn-BD, first load MUST default to English with single En/বাং toggle
            publicClient.DefaultRequestHeaders.Add("Accept-Language", "bn-BD,bn;q=0.9");
            HttpResponseMessage firstPublicResp = await publicClient.GetAsync(new Uri("/", UriKind.Relative));
            Assert.Equal(HttpStatusCode.OK, firstPublicResp.StatusCode);
            string firstPublicHtml = await firstPublicResp.Content.ReadAsStringAsync();

            Assert.Contains("<html lang=\"en\">", firstPublicHtml, StringComparison.Ordinal);
            Assert.Contains("data-language-toggle=\"true\"", firstPublicHtml, StringComparison.Ordinal);
            Assert.Contains("data-current-lang=\"en\"", firstPublicHtml, StringComparison.Ordinal);
            Assert.Contains("<input type=\"hidden\" name=\"culture\" value=\"bn\" />", firstPublicHtml, StringComparison.Ordinal);
            Assert.Equal("En", ExtractLanguageToggleLabel(firstPublicHtml));
            Assert.Contains(">Home<", firstPublicHtml, StringComparison.Ordinal);
            Assert.Contains(">Contact Us<", firstPublicHtml, StringComparison.Ordinal);

            // 2. First click on single toggle switches public/normal user to Bangla
            HttpResponseMessage switchToBnResp = await PostFormWithTokenAsync(
                publicClient,
                "/culture/set",
                ExtractAntiforgeryToken(firstPublicHtml),
                new Dictionary<string, string>
                {
                    ["culture"] = "bn",
                    ["returnUrl"] = "/"
                });
            Assert.Equal(HttpStatusCode.Redirect, switchToBnResp.StatusCode);
            Assert.Equal("/", switchToBnResp.Headers.Location?.ToString());

            string bnHomeHtml = await (await publicClient.GetAsync(new Uri("/", UriKind.Relative))).Content.ReadAsStringAsync();
            Assert.Contains("<html lang=\"bn\">", bnHomeHtml, StringComparison.Ordinal);
            Assert.Contains("data-current-lang=\"bn\"", bnHomeHtml, StringComparison.Ordinal);
            Assert.Contains("<input type=\"hidden\" name=\"culture\" value=\"en\" />", bnHomeHtml, StringComparison.Ordinal);
            Assert.Equal("বাং", ExtractLanguageToggleLabel(bnHomeHtml));
            Assert.Contains(">হোম<", bnHomeHtml, StringComparison.Ordinal);
            Assert.Contains(">সম্পর্কে<", bnHomeHtml, StringComparison.Ordinal);
            Assert.Contains(">যোগাযোগ<", bnHomeHtml, StringComparison.Ordinal);

            string bnLoginHtml = await (await publicClient.GetAsync(new Uri("/login", UriKind.Relative))).Content.ReadAsStringAsync();
            Assert.Contains("<html lang=\"bn\">", bnLoginHtml, StringComparison.Ordinal);
            Assert.Contains("স্বাগতম", bnLoginHtml, StringComparison.Ordinal);
            Assert.Contains("ইমেইল ঠিকানা", bnLoginHtml, StringComparison.Ordinal);

            // 3. Second click on the same button switches back to English
            HttpResponseMessage switchBackEnResp = await PostFormWithTokenAsync(
                publicClient,
                "/culture/set",
                ExtractAntiforgeryToken(bnHomeHtml),
                new Dictionary<string, string>
                {
                    ["culture"] = "en",
                    ["returnUrl"] = "/"
                });
            Assert.Equal(HttpStatusCode.Redirect, switchBackEnResp.StatusCode);

            string restoredEnHtml = await (await publicClient.GetAsync(new Uri("/", UriKind.Relative))).Content.ReadAsStringAsync();
            Assert.Contains("<html lang=\"en\">", restoredEnHtml, StringComparison.Ordinal);
            Assert.Contains("data-current-lang=\"en\"", restoredEnHtml, StringComparison.Ordinal);
            Assert.Equal("En", ExtractLanguageToggleLabel(restoredEnHtml));
            Assert.Contains(">Home<", restoredEnHtml, StringComparison.Ordinal);

            // 4. Bootstrap Owner & verify Admin desktop + mobile headers include the single En/বাং toggle and switch EN -> BN -> EN
            string setupHtml = await (await adminClient.GetAsync(new Uri("/setup", UriKind.Relative))).Content.ReadAsStringAsync();
            HttpResponseMessage setupPost = await PostFormWithTokenAsync(
                adminClient,
                "/setup",
                ExtractAntiforgeryToken(setupHtml),
                new Dictionary<string, string>
                {
                    ["Input.FullName"] = "Bilingual Owner",
                    ["Input.Email"] = "bilingual-owner@example.com",
                    ["Input.Password"] = StrongPassword,
                    ["Input.ConfirmPassword"] = StrongPassword
                });
            Assert.Equal(HttpStatusCode.Redirect, setupPost.StatusCode);

            string adminEnHtml = await (await adminClient.GetAsync(new Uri("/admin", UriKind.Relative))).Content.ReadAsStringAsync();
            Assert.Contains("<html lang=\"en\">", adminEnHtml, StringComparison.Ordinal);
            Assert.Contains("data-language-toggle=\"true\"", adminEnHtml, StringComparison.Ordinal);
            Assert.Contains("data-current-lang=\"en\"", adminEnHtml, StringComparison.Ordinal);
            Assert.Equal("En", ExtractLanguageToggleLabel(adminEnHtml));
            Assert.Contains("Admin Dashboard", adminEnHtml, StringComparison.Ordinal);
            Assert.Contains("Categories", adminEnHtml, StringComparison.Ordinal);
            Assert.Contains("Settings", adminEnHtml, StringComparison.Ordinal);

            // Click toggle in Admin -> Bangla
            HttpResponseMessage adminToBnResp = await PostFormWithTokenAsync(
                adminClient,
                "/culture/set",
                ExtractAntiforgeryToken(adminEnHtml),
                new Dictionary<string, string>
                {
                    ["culture"] = "bn",
                    ["returnUrl"] = "/admin"
                });
            Assert.Equal(HttpStatusCode.Redirect, adminToBnResp.StatusCode);
            Assert.Equal("/admin", adminToBnResp.Headers.Location?.ToString());

            string adminBnHtml = await (await adminClient.GetAsync(new Uri("/admin", UriKind.Relative))).Content.ReadAsStringAsync();
            Assert.Contains("<html lang=\"bn\">", adminBnHtml, StringComparison.Ordinal);
            Assert.Contains("data-current-lang=\"bn\"", adminBnHtml, StringComparison.Ordinal);
            Assert.Equal("বাং", ExtractLanguageToggleLabel(adminBnHtml));
            Assert.Contains("অ্যাডমিন ড্যাশবোর্ড", adminBnHtml, StringComparison.Ordinal);
            Assert.Contains("ক্যাটাগরি", adminBnHtml, StringComparison.Ordinal);
            Assert.Contains("সেটিংস", adminBnHtml, StringComparison.Ordinal);

            string adminSettingsBnHtml = await (await adminClient.GetAsync(new Uri("/admin/settings", UriKind.Relative))).Content.ReadAsStringAsync();
            Assert.Contains("<html lang=\"bn\">", adminSettingsBnHtml, StringComparison.Ordinal);
            Assert.Equal("বাং", ExtractLanguageToggleLabel(adminSettingsBnHtml));
            Assert.Contains("সাইট ও যোগাযোগ সেটিংস", adminSettingsBnHtml, StringComparison.Ordinal);

            string adminCategoriesBnHtml = await (await adminClient.GetAsync(new Uri("/admin/categories", UriKind.Relative))).Content.ReadAsStringAsync();
            Assert.Contains("<html lang=\"bn\">", adminCategoriesBnHtml, StringComparison.Ordinal);
            Assert.Contains("ক্যাটাগরি অনুসন্ধান", adminCategoriesBnHtml, StringComparison.Ordinal);

            // Click toggle again in Admin -> English
            HttpResponseMessage adminBackEnResp = await PostFormWithTokenAsync(
                adminClient,
                "/culture/set",
                ExtractAntiforgeryToken(adminBnHtml),
                new Dictionary<string, string>
                {
                    ["culture"] = "en",
                    ["returnUrl"] = "/admin"
                });
            Assert.Equal(HttpStatusCode.Redirect, adminBackEnResp.StatusCode);

            string adminRestoredEnHtml = await (await adminClient.GetAsync(new Uri("/admin", UriKind.Relative))).Content.ReadAsStringAsync();
            Assert.Contains("<html lang=\"en\">", adminRestoredEnHtml, StringComparison.Ordinal);
            Assert.Equal("En", ExtractLanguageToggleLabel(adminRestoredEnHtml));
            Assert.Contains("Admin Dashboard", adminRestoredEnHtml, StringComparison.Ordinal);
        }
        finally
        {
            await freshPostgres.DisposeAsync();
        }
    }

    private static HttpClient CreateBrowserClient(
        AppTestFactory factory,
        string clientIp = "203.0.113.10",
        bool allowAutoRedirect = true)
    {
        HttpClient client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = allowAutoRedirect,
            HandleCookies = true
        });
        client.DefaultRequestHeaders.Add(AppTestFactory.TestRemoteIpHeader, clientIp);
        return client;
    }

    private static string ExtractAntiforgeryToken(string html)
    {
        Match match = AntiforgeryInputRegex().Match(html);
        Assert.True(match.Success, "Could not locate __RequestVerificationToken hidden field in rendered HTML.");
        return match.Groups[1].Value;
    }

    private static string ExtractLanguageToggleLabel(string html)
    {
        Match match = LanguageToggleButtonRegex().Match(html);
        Assert.True(match.Success, "Could not locate single language toggle button in rendered HTML.");
        return match.Groups[1].Value.Trim();
    }

    private static async Task<HttpResponseMessage> PostFormWithTokenAsync(
        HttpClient client,
        string url,
        string antiforgeryToken,
        Dictionary<string, string> fields)
    {
        List<KeyValuePair<string, string>> payload =
        [
            new("__RequestVerificationToken", antiforgeryToken)
        ];
        foreach (KeyValuePair<string, string> kvp in fields)
        {
            payload.Add(new KeyValuePair<string, string>(kvp.Key, kvp.Value));
        }

        return await client.PostAsync(new Uri(url, UriKind.Relative), new FormUrlEncodedContent(payload));
    }
}
