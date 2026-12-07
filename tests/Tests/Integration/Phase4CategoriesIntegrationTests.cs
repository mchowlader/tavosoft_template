using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TavoSoft.App.Common.Results;
using TavoSoft.App.Data;
using TavoSoft.App.Data.Entities;
using TavoSoft.App.Features.Categories;
using TavoSoft.Contracts.Common;
using TavoSoft.Contracts.Features.Categories;
using TavoSoft.Tests.Infrastructure;
using Xunit;

namespace TavoSoft.Tests.Integration;

[Trait("Category", "PostgresIntegration")]
public sealed partial class Phase4CategoriesIntegrationTests
{
    private const string StrongPassword1 = "T@voSoft!2026Alpha";
    private const string StrongPassword2 = "S#curePlate!8842";

    [GeneratedRegex(@"<input[^>]*name=""__RequestVerificationToken""[^>]*value=""([^""]+)""", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex AntiforgeryInputRegex();

    [Fact]
    public async Task CategoriesCrud_SearchSortPagination_SoftDeleteUniqueReuse_AndAuditWork()
    {
        RealPostgresFixture freshPostgres = new();
        await freshPostgres.InitializeAsync();
        try
        {
            await using AppTestFactory factory = new(freshPostgres);
            using HttpClient ownerClient = CreateBrowserClient(factory, clientIp: "198.51.100.81", allowAutoRedirect: false);

            Guid ownerId = await BootstrapOwnerAndSignInAsync(ownerClient, factory);

            // 1. Create 4 categories (including Bengali name with auto-slug & inactive category)
            await CreateCategoryViaUiAsync(ownerClient, "Electronics", "electronics", "Gadgets and devices", 1, isActive: true);
            await CreateCategoryViaUiAsync(ownerClient, "ইলেকট্রনিক্স", "", "Bengali auto-slug test", 2, isActive: true);
            await CreateCategoryViaUiAsync(ownerClient, "Groceries", "groceries", "Daily food items", 3, isActive: true);
            await CreateCategoryViaUiAsync(ownerClient, "Archived Books", "archived-books", "Old catalog", 4, isActive: false);

            // Verify Bengali category received deterministic fallback slug matching regex
            Guid electronicsId;
            await using (AsyncServiceScope scope = factory.Services.CreateAsyncScope())
            {
                AppDbContext db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                Category? bengaliCat = await db.Categories.AsNoTracking().SingleOrDefaultAsync(c => c.Name == "ইলেকট্রনিক্স");
                Assert.NotNull(bengaliCat);
                Assert.StartsWith("cat-", bengaliCat.Slug, StringComparison.Ordinal);

                Category electronics = await db.Categories.AsNoTracking().SingleAsync(c => c.Slug == "electronics");
                electronicsId = electronics.Id;
                Assert.Equal(ownerId, electronics.CreatedBy);
                Assert.NotEqual(default, electronics.CreatedAtUtc);
                Assert.Null(electronics.UpdatedAtUtc);
            }

            // 2. Both-side pagination (?Page=1, ?Page=2, out-of-range ?Page=999)
            string page1Html = await (await ownerClient.GetAsync(new Uri("/admin/categories?Page=1&PageSize=2", UriKind.Relative))).Content.ReadAsStringAsync();
            Assert.Contains("Showing", page1Html, StringComparison.Ordinal);
            Assert.Contains("Next", page1Html, StringComparison.Ordinal);

            string page2Html = await (await ownerClient.GetAsync(new Uri("/admin/categories?Page=2&PageSize=2", UriKind.Relative))).Content.ReadAsStringAsync();
            Assert.Contains("Previous", page2Html, StringComparison.Ordinal);

            string page999Html = await (await ownerClient.GetAsync(new Uri("/admin/categories?Page=999&PageSize=2", UriKind.Relative))).Content.ReadAsStringAsync();
            Assert.Contains("Back to Page 1", page999Html, StringComparison.Ordinal);

            // 3. Search, IsActive filter, SortBy, and htmx list swap
            using HttpRequestMessage htmxFilterReq = new(HttpMethod.Get, "/admin/categories?Search=Archived&IsActive=false&SortBy=name");
            htmxFilterReq.Headers.Add("HX-Request", "true");
            htmxFilterReq.Headers.Add("HX-Target", "categories-list-region");
            HttpResponseMessage htmxFilterResp = await ownerClient.SendAsync(htmxFilterReq);
            Assert.Equal(HttpStatusCode.OK, htmxFilterResp.StatusCode);
            string filterHtml = await htmxFilterResp.Content.ReadAsStringAsync();
            Assert.Contains("Archived Books", filterHtml, StringComparison.Ordinal);
            Assert.DoesNotContain("Electronics", filterHtml, StringComparison.Ordinal);
            Assert.DoesNotContain("<!DOCTYPE html>", filterHtml, StringComparison.OrdinalIgnoreCase);

            // 3b. SortBy=created ("Newest First") puts Archived Books before Electronics; SortBy=createdAsc puts Electronics first
            string newestFirstHtml = await (await ownerClient.GetAsync(new Uri("/admin/categories?SortBy=created", UriKind.Relative))).Content.ReadAsStringAsync();
            Assert.True(
                newestFirstHtml.IndexOf("Archived Books", StringComparison.Ordinal)
                < newestFirstHtml.IndexOf("Electronics", StringComparison.Ordinal),
                "SortBy=created should render newest categories first.");

            string oldestFirstHtml = await (await ownerClient.GetAsync(new Uri("/admin/categories?SortBy=createdAsc", UriKind.Relative))).Content.ReadAsStringAsync();
            Assert.True(
                oldestFirstHtml.IndexOf("Electronics", StringComparison.Ordinal)
                < oldestFirstHtml.IndexOf("Archived Books", StringComparison.Ordinal),
                "SortBy=createdAsc should render oldest categories first.");

            // 3c. Auto-slug disambiguates distinct names normalizing to same base slug
            await CreateCategoryViaUiAsync(ownerClient, "Men & Wear", "", null, 5, isActive: true);
            await CreateCategoryViaUiAsync(ownerClient, "Men / Wear", "", null, 6, isActive: true);
            await using (AsyncServiceScope slugScope = factory.Services.CreateAsyncScope())
            {
                AppDbContext db = slugScope.ServiceProvider.GetRequiredService<AppDbContext>();
                string[] wearSlugs = await db.Categories.AsNoTracking()
                    .Where(c => c.Name == "Men & Wear" || c.Name == "Men / Wear")
                    .Select(c => c.Slug)
                    .ToArrayAsync();
                Assert.Equal(2, wearSlugs.Distinct(StringComparer.Ordinal).Count());
            }

            // 4. Edit Electronics and verify UpdatedBy / UpdatedAtUtc stamped
            HttpResponseMessage editGet = await ownerClient.GetAsync(new Uri($"/admin/categories/{electronicsId}/edit", UriKind.Relative));
            Assert.Equal(HttpStatusCode.OK, editGet.StatusCode);
            string editHtml = await editGet.Content.ReadAsStringAsync();
            uint currentVersion;
            await using (AsyncServiceScope scope = factory.Services.CreateAsyncScope())
            {
                AppDbContext db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                currentVersion = await db.Categories.AsNoTracking().Where(c => c.Id == electronicsId).Select(c => c.RowVersion).SingleAsync();
            }

            HttpResponseMessage editPost = await PostFormWithTokenAsync(
                ownerClient,
                $"/admin/categories/{electronicsId}/edit",
                ExtractAntiforgeryToken(editHtml),
                new Dictionary<string, string>
                {
                    ["Input.Name"] = "Electronics",
                    ["Input.Slug"] = "electronics",
                    ["Input.Description"] = "Updated electronics catalog",
                    ["Input.DisplayOrder"] = "10",
                    ["Input.IsActive"] = "true",
                    ["Input.RowVersion"] = currentVersion.ToString(System.Globalization.CultureInfo.InvariantCulture)
                });
            Assert.Equal(HttpStatusCode.Redirect, editPost.StatusCode);

            uint postUpdateVersion;
            await using (AsyncServiceScope scope = factory.Services.CreateAsyncScope())
            {
                AppDbContext db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                Category updated = await db.Categories.AsNoTracking().SingleAsync(c => c.Id == electronicsId);
                Assert.Equal("Updated electronics catalog", updated.Description);
                Assert.Equal(10, updated.DisplayOrder);
                Assert.Equal(ownerId, updated.UpdatedBy);
                Assert.NotNull(updated.UpdatedAtUtc);
                Assert.NotEqual(currentVersion, updated.RowVersion);
                postUpdateVersion = updated.RowVersion;
            }

            // 5. Soft-delete Electronics -> hidden from active queries, audit columns stamped, partial unique index frees name/slug!
            string listHtml = await (await ownerClient.GetAsync(new Uri("/admin/categories", UriKind.Relative))).Content.ReadAsStringAsync();
            HttpResponseMessage deletePost = await PostFormWithTokenAsync(
                ownerClient,
                "/admin/categories/delete",
                ExtractAntiforgeryToken(listHtml),
                new Dictionary<string, string>
                {
                    ["Id"] = electronicsId.ToString(),
                    ["RowVersion"] = postUpdateVersion.ToString(System.Globalization.CultureInfo.InvariantCulture)
                });
            Assert.Equal(HttpStatusCode.Redirect, deletePost.StatusCode);

            await using (AsyncServiceScope scope = factory.Services.CreateAsyncScope())
            {
                AppDbContext db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                Assert.False(await db.Categories.AsNoTracking().AnyAsync(c => c.Id == electronicsId));

                Category softDeleted = await db.Categories.IgnoreQueryFilters().AsNoTracking().SingleAsync(c => c.Id == electronicsId);
                Assert.True(softDeleted.IsDeleted);
                Assert.NotNull(softDeleted.DeletedAtUtc);
                Assert.Equal(ownerId, softDeleted.DeletedBy);
                Assert.Equal("Updated electronics catalog", softDeleted.Description);
            }

            // Re-create "Electronics" (slug "electronics") succeeds without unique violation!
            await CreateCategoryViaUiAsync(ownerClient, "Electronics", "electronics", "Recreated after soft-delete", 1, isActive: true);

            // Verify AuditLog recorded categories.created, categories.updated, categories.deleted with real client IP
            await using (AsyncServiceScope scope = factory.Services.CreateAsyncScope())
            {
                AppDbContext db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                string[] actions = await db.AuditLogs
                    .AsNoTracking()
                    .Where(a => a.EntityType == "Category")
                    .Select(a => a.Action)
                    .ToArrayAsync();

                Assert.Contains("categories.created", actions);
                Assert.Contains("categories.updated", actions);
                Assert.Contains("categories.deleted", actions);

                string? recordedIp = await db.AuditLogs
                    .AsNoTracking()
                    .Where(a => a.Action == "categories.created")
                    .Select(a => a.ClientIp != null ? a.ClientIp.ToString() : null)
                    .FirstOrDefaultAsync();
                Assert.Equal("198.51.100.81", recordedIp);
            }
        }
        finally
        {
            await freshPostgres.DisposeAsync();
        }
    }

    [Fact]
    public async Task Categories_XminOptimisticConcurrency_And_DuplicateConflict_RejectStaleOrConflictingWrites()
    {
        RealPostgresFixture freshPostgres = new();
        await freshPostgres.InitializeAsync();
        try
        {
            await using AppTestFactory factory = new(freshPostgres);
            using HttpClient ownerClient = CreateBrowserClient(factory, clientIp: "198.51.100.82", allowAutoRedirect: false);
            await BootstrapOwnerAndSignInAsync(ownerClient, factory);

            await CreateCategoryViaUiAsync(ownerClient, "Books", "books", "Initial description", 1, isActive: true);
            await CreateCategoryViaUiAsync(ownerClient, "Music", "music", "Music catalog", 2, isActive: true);

            Guid booksId;
            uint initialRowVersion;
            await using (AsyncServiceScope scope = factory.Services.CreateAsyncScope())
            {
                AppDbContext db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                Category books = await db.Categories.AsNoTracking().SingleAsync(c => c.Slug == "books");
                booksId = books.Id;
                initialRowVersion = books.RowVersion;
            }

            // Concurrent User A updates Books first
            await using (AsyncServiceScope scopeA = factory.Services.CreateAsyncScope())
            {
                UpdateCategoryHandler updateHandler = scopeA.ServiceProvider.GetRequiredService<UpdateCategoryHandler>();
                Result<CategoryDetailDto> userAResult = await updateHandler.HandleAsync(new UpdateCategoryRequest
                {
                    Id = booksId,
                    Name = "Books & Magazines",
                    Slug = "books",
                    Description = "Updated by User A",
                    DisplayOrder = 5,
                    IsActive = true,
                    RowVersion = initialRowVersion
                });

                Assert.True(userAResult.IsSuccess);
                Assert.NotEqual(initialRowVersion, userAResult.Value.RowVersion);
            }

            // Concurrent User B submits stale RowVersion via HTTP POST -> MUST be rejected with conflict and preserve User A's data
            string editPageHtml = await (await ownerClient.GetAsync(new Uri($"/admin/categories/{booksId}/edit", UriKind.Relative))).Content.ReadAsStringAsync();
            HttpResponseMessage stalePost = await PostFormWithTokenAsync(
                ownerClient,
                $"/admin/categories/{booksId}/edit",
                ExtractAntiforgeryToken(editPageHtml),
                new Dictionary<string, string>
                {
                    ["Input.Name"] = "Stale Overwrite Attempt",
                    ["Input.Slug"] = "books",
                    ["Input.Description"] = "Should never save",
                    ["Input.DisplayOrder"] = "99",
                    ["Input.IsActive"] = "true",
                    ["Input.RowVersion"] = initialRowVersion.ToString(System.Globalization.CultureInfo.InvariantCulture)
                });

            Assert.Equal(HttpStatusCode.OK, stalePost.StatusCode);
            string staleResponseHtml = await stalePost.Content.ReadAsStringAsync();
            Assert.Contains("modified by another user", staleResponseHtml, StringComparison.OrdinalIgnoreCase);

            // Stale DeleteCategoryHandler and omitted/zero RowVersion (both handler and HTTP POST) MUST reject with Conflict
            await using (AsyncServiceScope scopeDel = factory.Services.CreateAsyncScope())
            {
                DeleteCategoryHandler delHandler = scopeDel.ServiceProvider.GetRequiredService<DeleteCategoryHandler>();
                Result staleDelete = await delHandler.HandleAsync(new DeleteCategoryRequest
                {
                    Id = booksId,
                    RowVersion = initialRowVersion
                });
                Assert.True(staleDelete.IsFailure);
                Assert.Equal(ErrorKind.Conflict, staleDelete.Error!.Kind);

                Result zeroVersionDelete = await delHandler.HandleAsync(new DeleteCategoryRequest
                {
                    Id = booksId,
                    RowVersion = 0
                });
                Assert.True(zeroVersionDelete.IsFailure);
                Assert.Equal(ErrorKind.Conflict, zeroVersionDelete.Error!.Kind);
            }

            string catIndexHtml = await (await ownerClient.GetAsync(new Uri("/admin/categories", UriKind.Relative))).Content.ReadAsStringAsync();
            HttpResponseMessage omittedVersionPost = await PostFormWithTokenAsync(
                ownerClient,
                "/admin/categories/delete",
                ExtractAntiforgeryToken(catIndexHtml),
                new Dictionary<string, string> { ["Id"] = booksId.ToString() });
            Assert.Equal(HttpStatusCode.Redirect, omittedVersionPost.StatusCode);

            await using (AsyncServiceScope verifyScope = factory.Services.CreateAsyncScope())
            {
                AppDbContext db = verifyScope.ServiceProvider.GetRequiredService<AppDbContext>();
                Assert.True(await db.Categories.AsNoTracking().AnyAsync(c => c.Id == booksId));
            }

            // Duplicate Name / Slug conflict check (case-insensitive)
            await using (AsyncServiceScope scopeDup = factory.Services.CreateAsyncScope())
            {
                CreateCategoryHandler createHandler = scopeDup.ServiceProvider.GetRequiredService<CreateCategoryHandler>();
                Result<Guid> dupName = await createHandler.HandleAsync(new CreateCategoryRequest
                {
                    Name = "  music  ",
                    Slug = "music-other"
                });
                Assert.True(dupName.IsFailure);
                Assert.Equal(ErrorKind.Conflict, dupName.Error!.Kind);

                AppDbContext db = scopeDup.ServiceProvider.GetRequiredService<AppDbContext>();
                Category persisted = await db.Categories.AsNoTracking().SingleAsync(c => c.Id == booksId);
                Assert.Equal("Books & Magazines", persisted.Name);
                Assert.Equal("Updated by User A", persisted.Description);
            }
        }
        finally
        {
            await freshPostgres.DisposeAsync();
        }
    }

    [Fact]
    public async Task Categories_Permissions_DualSideValidation_ProgressiveHtmxForms_And_CsrfWork()
    {
        RealPostgresFixture freshPostgres = new();
        await freshPostgres.InitializeAsync();
        try
        {
            await using AppTestFactory factory = new(freshPostgres);
            using HttpClient ownerClient = CreateBrowserClient(factory, clientIp: "198.51.100.83", allowAutoRedirect: false);
            using HttpClient staffClient = CreateBrowserClient(factory, clientIp: "198.51.100.84", allowAutoRedirect: false);

            await BootstrapOwnerAndSignInAsync(ownerClient, factory);
            await CreateCategoryViaUiAsync(ownerClient, "Sample Category", "sample-category", null, 1, isActive: true);

            Guid categoryId;
            await using (AsyncServiceScope scope = factory.Services.CreateAsyncScope())
            {
                AppDbContext db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                categoryId = await db.Categories.AsNoTracking().Where(c => c.Slug == "sample-category").Select(c => c.Id).SingleAsync();
            }

            // 1. Progressive enhancement: non-htmx vs htmx Create & Edit
            HttpResponseMessage fullCreateGet = await ownerClient.GetAsync(new Uri("/admin/categories/create", UriKind.Relative));
            Assert.Equal(HttpStatusCode.OK, fullCreateGet.StatusCode);
            string fullCreateHtml = await fullCreateGet.Content.ReadAsStringAsync();
            Assert.Contains("<!DOCTYPE html>", fullCreateHtml, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(@"hx-target=""#app-modal-body""", fullCreateHtml, StringComparison.Ordinal);
            Assert.Contains("required", fullCreateHtml, StringComparison.OrdinalIgnoreCase);
            Assert.Contains(@"minlength=""2""", fullCreateHtml, StringComparison.OrdinalIgnoreCase);
            Assert.Contains(@"pattern=""^[a-z0-9]+(?:-[a-z0-9]+)*$""", fullCreateHtml, StringComparison.OrdinalIgnoreCase);

            using HttpRequestMessage htmxGetCreate = new(HttpMethod.Get, "/admin/categories/create");
            htmxGetCreate.Headers.Add("HX-Request", "true");
            HttpResponseMessage htmxCreateGetResp = await ownerClient.SendAsync(htmxGetCreate);
            Assert.Equal(HttpStatusCode.OK, htmxCreateGetResp.StatusCode);
            string htmxCreatePartial = await htmxCreateGetResp.Content.ReadAsStringAsync();
            Assert.DoesNotContain("<!DOCTYPE html>", htmxCreatePartial, StringComparison.OrdinalIgnoreCase);
            Assert.Contains(@"hx-post=""/admin/categories/create""", htmxCreatePartial, StringComparison.Ordinal);

            // htmx POST invalid -> returns _Form partial with validation errors
            using HttpRequestMessage htmxInvalidPost = new(HttpMethod.Post, "/admin/categories/create")
            {
                Content = new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["__RequestVerificationToken"] = ExtractAntiforgeryToken(htmxCreatePartial),
                    ["Input.Name"] = "A",
                    ["Input.Slug"] = "BAD SLUG"
                })
            };
            htmxInvalidPost.Headers.Add("HX-Request", "true");
            HttpResponseMessage htmxInvalidResp = await ownerClient.SendAsync(htmxInvalidPost);
            Assert.Equal(HttpStatusCode.OK, htmxInvalidResp.StatusCode);
            string htmxInvalidHtml = await htmxInvalidResp.Content.ReadAsStringAsync();
            Assert.Contains("between 2 and 100", htmxInvalidHtml, StringComparison.OrdinalIgnoreCase);

            // htmx POST valid -> triggers HX-Trigger closeModal + HX-Redirect
            using HttpRequestMessage htmxValidPost = new(HttpMethod.Post, "/admin/categories/create")
            {
                Content = new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["__RequestVerificationToken"] = ExtractAntiforgeryToken(htmxInvalidHtml),
                    ["Input.Name"] = "Modal Category",
                    ["Input.Slug"] = "modal-category",
                    ["Input.DisplayOrder"] = "2",
                    ["Input.IsActive"] = "true"
                })
            };
            htmxValidPost.Headers.Add("HX-Request", "true");
            HttpResponseMessage htmxValidResp = await ownerClient.SendAsync(htmxValidPost);
            Assert.Equal(HttpStatusCode.OK, htmxValidResp.StatusCode);
            Assert.Contains("closeModal", htmxValidResp.Headers.GetValues("HX-Trigger").Single(), StringComparison.Ordinal);
            Assert.Equal("/admin/categories", htmxValidResp.Headers.GetValues("HX-Redirect").Single());

            // 2. Global CSRF enforcement on Categories POST routes (missing token -> 400 Bad Request)
            HttpResponseMessage missingCsrfCreate = await ownerClient.PostAsync(
                new Uri("/admin/categories/create", UriKind.Relative),
                new FormUrlEncodedContent(new Dictionary<string, string> { ["Input.Name"] = "CSRF Blocked" }));
            Assert.Equal(HttpStatusCode.BadRequest, missingCsrfCreate.StatusCode);

            HttpResponseMessage missingCsrfDelete = await ownerClient.PostAsync(
                new Uri("/admin/categories/delete", UriKind.Relative),
                new FormUrlEncodedContent(new Dictionary<string, string> { ["Id"] = categoryId.ToString() }));
            Assert.Equal(HttpStatusCode.BadRequest, missingCsrfDelete.StatusCode);

            // 3. Permission enforcement: create Staff with ONLY categories.view -> cannot Create/Edit/Delete and UI hides mutation buttons
            string createRoleHtml = await (await ownerClient.GetAsync(new Uri("/admin/roles/create", UriKind.Relative))).Content.ReadAsStringAsync();
            await PostFormWithTokenAsync(
                ownerClient,
                "/admin/roles/create",
                ExtractAntiforgeryToken(createRoleHtml),
                new Dictionary<string, string>
                {
                    ["Input.Name"] = "CategoryViewer",
                    ["Input.PermissionCodes"] = CategoriesPermissions.View
                });

            Guid roleId;
            await using (AsyncServiceScope scope = factory.Services.CreateAsyncScope())
            {
                AppDbContext db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                roleId = await db.Roles.AsNoTracking().Where(r => r.Name == "CategoryViewer").Select(r => r.Id).SingleAsync();
            }

            string staffEmail = $"cat-viewer-{Guid.NewGuid():N}@example.com";
            string inviteHtml = await (await ownerClient.GetAsync(new Uri("/admin/staff/invite", UriKind.Relative))).Content.ReadAsStringAsync();
            await PostFormWithTokenAsync(
                ownerClient,
                "/admin/staff/invite",
                ExtractAntiforgeryToken(inviteHtml),
                new Dictionary<string, string>
                {
                    ["Input.FullName"] = "Category Viewer",
                    ["Input.Email"] = staffEmail,
                    ["Input.RoleIds"] = roleId.ToString()
                });

            string inviteToken = factory.EmailSink.ExtractTokenFromLatestEmail(staffEmail);
            string acceptHtml = await (await staffClient.GetAsync(new Uri($"/staff/accept-invite?token={Uri.EscapeDataString(inviteToken)}", UriKind.Relative))).Content.ReadAsStringAsync();
            await PostFormWithTokenAsync(
                staffClient,
                "/staff/accept-invite",
                ExtractAntiforgeryToken(acceptHtml),
                new Dictionary<string, string>
                {
                    ["Input.Token"] = inviteToken,
                    ["Input.Password"] = StrongPassword2,
                    ["Input.ConfirmPassword"] = StrongPassword2
                });

            string staffLoginHtml = await (await staffClient.GetAsync(new Uri("/login", UriKind.Relative))).Content.ReadAsStringAsync();
            await PostFormWithTokenAsync(
                staffClient,
                "/login",
                ExtractAntiforgeryToken(staffLoginHtml),
                new Dictionary<string, string>
                {
                    ["Input.Email"] = staffEmail,
                    ["Input.Password"] = StrongPassword2
                });

            HttpResponseMessage viewerListResp = await staffClient.GetAsync(new Uri("/admin/categories", UriKind.Relative));
            Assert.Equal(HttpStatusCode.OK, viewerListResp.StatusCode);
            string viewerListHtml = await viewerListResp.Content.ReadAsStringAsync();
            Assert.Contains("Sample Category", viewerListHtml, StringComparison.Ordinal);
            Assert.DoesNotContain("/admin/categories/create", viewerListHtml, StringComparison.Ordinal);
            Assert.DoesNotContain("/admin/categories/delete", viewerListHtml, StringComparison.Ordinal);
            Assert.DoesNotContain($"/admin/categories/{categoryId}/edit", viewerListHtml, StringComparison.Ordinal);

            AssertForbiddenRedirect(await staffClient.GetAsync(new Uri("/admin/categories/create", UriKind.Relative)));
            AssertForbiddenRedirect(await staffClient.GetAsync(new Uri($"/admin/categories/{categoryId}/edit", UriKind.Relative)));
            AssertForbiddenRedirect(await PostFormWithTokenAsync(
                staffClient,
                "/admin/categories/delete",
                ExtractAntiforgeryToken(viewerListHtml.Contains("__RequestVerificationToken", StringComparison.Ordinal)
                    ? viewerListHtml
                    : await (await staffClient.GetAsync(new Uri("/admin", UriKind.Relative))).Content.ReadAsStringAsync()),
                new Dictionary<string, string> { ["Id"] = categoryId.ToString() }));
        }
        finally
        {
            await freshPostgres.DisposeAsync();
        }
    }

    private static async Task<Guid> BootstrapOwnerAndSignInAsync(HttpClient client, AppTestFactory factory)
    {
        string ownerEmail = $"cat-owner-{Guid.NewGuid():N}@example.com";
        string setupHtml = await (await client.GetAsync(new Uri("/setup", UriKind.Relative))).Content.ReadAsStringAsync();
        HttpResponseMessage postSetup = await PostFormWithTokenAsync(
            client,
            "/setup",
            ExtractAntiforgeryToken(setupHtml),
            new Dictionary<string, string>
            {
                ["Input.FullName"] = "Category Owner",
                ["Input.Email"] = ownerEmail,
                ["Input.Password"] = StrongPassword1,
                ["Input.ConfirmPassword"] = StrongPassword1
            });
        Assert.Equal(HttpStatusCode.Redirect, postSetup.StatusCode);

        await using AsyncServiceScope scope = factory.Services.CreateAsyncScope();
        AppDbContext db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.Users.AsNoTracking().Where(u => u.Email == ownerEmail).Select(u => u.Id).SingleAsync();
    }

    private static async Task CreateCategoryViaUiAsync(
        HttpClient client,
        string name,
        string slug,
        string? description,
        int displayOrder,
        bool isActive)
    {
        string createHtml = await (await client.GetAsync(new Uri("/admin/categories/create", UriKind.Relative))).Content.ReadAsStringAsync();
        HttpResponseMessage resp = await PostFormWithTokenAsync(
            client,
            "/admin/categories/create",
            ExtractAntiforgeryToken(createHtml),
            new Dictionary<string, string>
            {
                ["Input.Name"] = name,
                ["Input.Slug"] = slug,
                ["Input.Description"] = description ?? string.Empty,
                ["Input.DisplayOrder"] = displayOrder.ToString(System.Globalization.CultureInfo.InvariantCulture),
                ["Input.IsActive"] = isActive ? "true" : "false"
            });

        Assert.Equal(HttpStatusCode.Redirect, resp.StatusCode);
        Assert.Equal("/admin/categories", resp.Headers.Location?.ToString());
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

    private static void AssertForbiddenRedirect(HttpResponseMessage response)
    {
        if (response.StatusCode == HttpStatusCode.Forbidden)
        {
            return;
        }

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Uri? location = response.Headers.Location;
        Assert.NotNull(location);
        string path = location.IsAbsoluteUri ? location.AbsolutePath : location.OriginalString;
        Assert.StartsWith("/access-denied", path, StringComparison.OrdinalIgnoreCase);
    }
}
