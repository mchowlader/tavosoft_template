using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TavoSoft.App.Common.Storage;
using TavoSoft.App.Data;
using TavoSoft.App.Data.Entities;
using TavoSoft.Tests.Infrastructure;
using Xunit;

namespace TavoSoft.Tests.Integration;

[Trait("Category", "PostgresIntegration")]
public sealed partial class AboutAndFooterIntegrationTests
{
    private const string StrongPassword = "T@voSoft!2026Alpha";

    [GeneratedRegex(@"<input[^>]*name=""__RequestVerificationToken""[^>]*value=""([^""]+)""", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex AntiforgeryInputRegex();

    [Fact]
    public async Task UnifiedFooter_And_ModularAboutSections_WorkEndToEnd()
    {
        RealPostgresFixture freshPostgres = new();
        await freshPostgres.InitializeAsync();
        List<string> filesToCleanup = [];
        try
        {
            await using AppTestFactory factory = new(freshPostgres);
            using HttpClient ownerClient = CreateBrowserClient(factory, clientIp: "198.51.100.61", allowAutoRedirect: false);
            using HttpClient anonClient = CreateBrowserClient(factory, clientIp: "198.51.100.62", allowAutoRedirect: false);

            // 1. Bootstrap Owner
            string setupHtml = await (await ownerClient.GetAsync(new Uri("/setup", UriKind.Relative))).Content.ReadAsStringAsync();
            await PostFormWithTokenAsync(
                ownerClient,
                "/setup",
                ExtractAntiforgeryToken(setupHtml),
                new Dictionary<string, string>
                {
                    ["Input.FullName"] = "About Owner",
                    ["Input.Email"] = "about-owner@example.com",
                    ["Input.Password"] = StrongPassword,
                    ["Input.ConfirmPassword"] = StrongPassword
                });

            // 2. Default /about renders TavoSoft capabilities showcase, and unified footer has Developed by TavoSoft without duplicate footer About link
            foreach (string path in new[] { "/", "/about", "/contact" })
            {
                HttpResponseMessage resp = await anonClient.GetAsync(new Uri(path, UriKind.Relative));
                if (resp.StatusCode != HttpStatusCode.OK)
                {
                    await using AsyncServiceScope errScope = factory.Services.CreateAsyncScope();
                    AppDbContext errDb = errScope.ServiceProvider.GetRequiredService<AppDbContext>();
                    string errInfo = string.Join(" || ", await errDb.ErrorLogs.AsNoTracking().Select(e => $"{e.ExceptionType}: {e.Message}").ToListAsync());
                    Assert.Fail($"Path '{path}' returned {(int)resp.StatusCode}. Errors: {errInfo}");
                }

                string html = await resp.Content.ReadAsStringAsync();
                Assert.Contains("Developed by", html, StringComparison.Ordinal);
                Assert.Contains("TavoSoft", html, StringComparison.Ordinal);
                Assert.DoesNotContain("<a href=\"/about\" class=\"hover:text-[var(--ts-text)]\">About</a>", html, StringComparison.Ordinal);
            }

            string defaultAboutHtml = await (await anonClient.GetAsync(new Uri("/about", UriKind.Relative))).Content.ReadAsStringAsync();
            Assert.Contains("What We Build", defaultAboutHtml, StringComparison.Ordinal);
            Assert.Contains("How We Deliver", defaultAboutHtml, StringComparison.Ordinal);

            // 3. Update CopyrightText in /admin/settings and verify it updates both public and admin footers
            string settingsHtml = await (await ownerClient.GetAsync(new Uri("/admin/settings", UriKind.Relative))).Content.ReadAsStringAsync();
            using (MultipartFormDataContent settingsForm = new())
            {
                settingsForm.Add(new StringContent(ExtractAntiforgeryToken(settingsHtml)), "__RequestVerificationToken");
                settingsForm.Add(new StringContent("Client Brand Ltd"), "Input.BusinessName");
                settingsForm.Add(new StringContent("Custom Tagline Here"), "Input.Tagline");
                settingsForm.Add(new StringContent("+8801710025023"), "Input.WhatsAppNumber");
                settingsForm.Add(new StringContent("support@clientbrand.example"), "Input.SupportEmail");
                settingsForm.Add(new StringContent("© 2026 Client Brand Ltd. All rights reserved."), "Input.CopyrightText");
                settingsForm.Add(new StringContent("0"), "Input.RowVersion");

                HttpResponseMessage saveSettings = await ownerClient.PostAsync(new Uri("/admin/settings", UriKind.Relative), settingsForm);
                Assert.Equal(HttpStatusCode.Redirect, saveSettings.StatusCode);
            }

            string publicAfterSettings = await (await anonClient.GetAsync(new Uri("/about", UriKind.Relative))).Content.ReadAsStringAsync();
            string adminAfterSettings = await (await ownerClient.GetAsync(new Uri("/admin", UriKind.Relative))).Content.ReadAsStringAsync();
            Assert.Contains("Client Brand Ltd. All rights reserved.", publicAfterSettings, StringComparison.Ordinal);
            Assert.Contains("Client Brand Ltd. All rights reserved.", adminAfterSettings, StringComparison.Ordinal);
            Assert.Contains("Developed by", adminAfterSettings, StringComparison.Ordinal);

            // 4. Create 2 modular About sections (one with PNG image + Left alignment, one text-only)
            byte[] validPng =
            [
                0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A,
                0x00, 0x00, 0x00, 0x0D, (byte)'I', (byte)'H', (byte)'D', (byte)'R',
                0x00, 0x00, 0x00, 0x64, 0x00, 0x00, 0x00, 0x64
            ];

            string createHtml1 = await (await ownerClient.GetAsync(new Uri("/admin/about/create", UriKind.Relative))).Content.ReadAsStringAsync();
            using (MultipartFormDataContent form1 = new())
            {
                form1.Add(new StringContent(ExtractAntiforgeryToken(createHtml1)), "__RequestVerificationToken");
                form1.Add(new StringContent("Our Story"), "Input.Title");
                form1.Add(new StringContent("Founded 2020"), "Input.Badge");
                form1.Add(new StringContent("We started with a clear mission to automate retail operations."), "Input.Body");
                form1.Add(new StringContent("Left"), "Input.ImageAlignment");
                form1.Add(new StringContent("1"), "Input.DisplayOrder");
                form1.Add(new StringContent("true"), "Input.IsActive");
                form1.Add(new ByteArrayContent(validPng), "Input.ImageFile", "story.png");

                HttpResponseMessage createResp1 = await ownerClient.PostAsync(new Uri("/admin/about/create", UriKind.Relative), form1);
                Assert.Equal(HttpStatusCode.Redirect, createResp1.StatusCode);
            }

            string createHtml2 = await (await ownerClient.GetAsync(new Uri("/admin/about/create", UriKind.Relative))).Content.ReadAsStringAsync();
            using (MultipartFormDataContent form2 = new())
            {
                form2.Add(new StringContent(ExtractAntiforgeryToken(createHtml2)), "__RequestVerificationToken");
                form2.Add(new StringContent("Our Vision"), "Input.Title");
                form2.Add(new StringContent("Building reliable software for growing businesses across Bangladesh."), "Input.Body");
                form2.Add(new StringContent("Right"), "Input.ImageAlignment");
                form2.Add(new StringContent("2"), "Input.DisplayOrder");
                form2.Add(new StringContent("true"), "Input.IsActive");

                HttpResponseMessage createResp2 = await ownerClient.PostAsync(new Uri("/admin/about/create", UriKind.Relative), form2);
                Assert.Equal(HttpStatusCode.Redirect, createResp2.StatusCode);
            }

            string? uploadedImagePath;
            Guid firstSectionId;
            uint firstRowVersion;
            await using (AsyncServiceScope scope = factory.Services.CreateAsyncScope())
            {
                AppDbContext db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                AboutSection first = await db.AboutSections.AsNoTracking().SingleAsync(x => x.Title == "Our Story");
                uploadedImagePath = first.ImagePath;
                firstSectionId = first.Id;
                firstRowVersion = first.RowVersion;
            }

            Assert.False(string.IsNullOrWhiteSpace(uploadedImagePath));
            Assert.StartsWith("/uploads/about/about-", uploadedImagePath, StringComparison.Ordinal);

            IFileStorage fileStorage = factory.Services.GetRequiredService<IFileStorage>();
            string uploadedDiskPath = Path.Combine(fileStorage.PublicRootPath, "about", Path.GetFileName(uploadedImagePath));
            filesToCleanup.Add(uploadedDiskPath);
            Assert.True(File.Exists(uploadedDiskPath));

            HttpResponseMessage imageResp = await anonClient.GetAsync(new Uri(uploadedImagePath, UriKind.Relative));
            Assert.Equal(HttpStatusCode.OK, imageResp.StatusCode);

            string customAboutHtml = await (await anonClient.GetAsync(new Uri("/about", UriKind.Relative))).Content.ReadAsStringAsync();
            Assert.Contains("Our Story", customAboutHtml, StringComparison.Ordinal);
            Assert.Contains("Our Vision", customAboutHtml, StringComparison.Ordinal);
            Assert.Contains(uploadedImagePath, customAboutHtml, StringComparison.Ordinal);
            Assert.True(
                customAboutHtml.IndexOf("Our Story", StringComparison.Ordinal) < customAboutHtml.IndexOf("Our Vision", StringComparison.Ordinal),
                "Custom About sections must render in DisplayOrder order.");

            // 5. Soft-delete first section
            string adminListHtml = await (await ownerClient.GetAsync(new Uri("/admin/about", UriKind.Relative))).Content.ReadAsStringAsync();
            HttpResponseMessage deleteResp = await PostFormWithTokenAsync(
                ownerClient,
                "/admin/about/delete",
                ExtractAntiforgeryToken(adminListHtml),
                new Dictionary<string, string>
                {
                    ["Id"] = firstSectionId.ToString(),
                    ["RowVersion"] = firstRowVersion.ToString(System.Globalization.CultureInfo.InvariantCulture)
                });
            Assert.Equal(HttpStatusCode.Redirect, deleteResp.StatusCode);

            string afterDeleteAboutHtml = await (await anonClient.GetAsync(new Uri("/about", UriKind.Relative))).Content.ReadAsStringAsync();
            Assert.DoesNotContain("Our Story", afterDeleteAboutHtml, StringComparison.Ordinal);
            Assert.Contains("Our Vision", afterDeleteAboutHtml, StringComparison.Ordinal);
        }
        finally
        {
            foreach (string path in filesToCleanup)
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }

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
