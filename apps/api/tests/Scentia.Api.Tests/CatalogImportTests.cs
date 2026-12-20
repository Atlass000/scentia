using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Scentia.Api.Tests.Support;
using Scentia.Catalog.Application;
using Scentia.Catalog.Domain;
using Scentia.Catalog.Infrastructure;
using Scentia.Catalog.Infrastructure.Sources;
using Scentia.Contracts;

namespace Scentia.Api.Tests;

/// <summary>Open Beauty Facts adapter and CSV import (F10 follow-up). Fixtures only: nothing here may reach the network.</summary>
public sealed class ObfSourceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 20, 3, 0, 0, TimeSpan.Zero);

    private const string Fixture = """
        {"count":4,"products":[
          {"code":"3600000000001","product_name":"Nuit d'Or","brands":"Maison Test, Other","image_front_url":"https://images.openbeautyfacts.org/images/products/360/000/000/0001/front_en.4.400.jpg",
           "images":{"front_en":{"imgid":"1","rev":"4"},"1":{"uploader":"jane_doe","uploaded_t":1700000000}},"last_modified_t":1766200000},
          {"code":"3600000000002","product_name":"No Photo","brands":"Maison Test","last_modified_t":1766300000},
          {"code":"3600000000003","product_name":"Evil Photo","brands":"Maison Test","image_front_front_url":"x","image_front_url":"http://evil.example/p.jpg","last_modified_t":1766100000},
          {"code":"not-a-barcode","product_name":"Bad Code","brands":"Maison Test"},
          {"code":"3600000000004","product_name":"","brands":"Maison Test"},
          {"code":"3600000000005","product_name":"No Brand"},
          "junk", 7
        ]}
        """;

    [Fact]
    public void The_parser_keeps_safe_products_and_skips_the_rest()
    {
        var items = ObfParser.Parse(Fixture);
        Assert.Equal(["3600000000001", "3600000000002", "3600000000003"], items.Select(i => i.Code));
        Assert.Equal(("Nuit d'Or", "Maison Test", "jane_doe"), (items[0].Name, items[0].Brand, items[0].Uploader));
        Assert.StartsWith("https://images.openbeautyfacts.org/", items[0].PhotoUrl);
        Assert.Null(items[1].PhotoUrl);
        Assert.Null(items[2].PhotoUrl); // foreign host and plain http are dropped
        Assert.Empty(ObfParser.Parse("nope"));
        Assert.Empty(ObfParser.Parse("{}"));
        Assert.Empty(ObfParser.Parse("""{"products":{}}"""));
    }

    private sealed class CannedHandler(string answer, List<Uri> seen) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            seen.Add(request.RequestUri!);
            if (request.RequestUri!.Host != "world.openbeautyfacts.org") throw new InvalidOperationException("Unexpected host " + request.RequestUri.Host);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(answer) });
        }
    }

    [Fact]
    public async Task The_source_gives_odbl_records_and_a_cc_by_sa_photo_with_author_and_page()
    {
        var seen = new List<Uri>();
        var options = Options.Create(new SourceSyncOptions { MinIntervalMs = 0 });
        var source = new OpenBeautyFactsSource(new HttpClient(new CannedHandler(Fixture, seen)), new OpenSourceGate(options, TimeProvider.System), TimeProvider.System);

        var batch = await source.FetchChangedSinceAsync(null, 500, CancellationToken.None);

        Assert.Equal("obf", source.Id);
        Assert.Equal(["3600000000003", "3600000000001", "3600000000002"], batch.Records.Select(r => r.SourceId)); // oldest first
        var first = batch.Records.Single(r => r.SourceId == "3600000000001");
        Assert.Equal(("obf", "ODbL", null), (first.Source, first.Licence, first.Year));
        Assert.Equal("CC BY-SA", first.Photo!.Licence);
        Assert.Contains("jane_doe", first.Photo.Author);
        Assert.Equal("https://world.openbeautyfacts.org/product/3600000000001", first.Photo.SourceUrl);
        Assert.Single(seen);
        Assert.Equal("https", seen[0].Scheme);
        // what the rules do with it: licence and photo both pass
        var (verdict, clean) = CandidateRules.Check(first, Now);
        Assert.Equal(CandidateVerdict.Ok, verdict);
        Assert.NotNull(clean!.Photo);
        Assert.NotNull(batch.NextCursor);
    }

    [Fact]
    public void The_request_is_bounded_asks_for_perfumes_since_the_cursor_and_names_no_person()
    {
        var uri = OpenBeautyFactsSource.RequestFor(Now, 5000);
        Assert.Equal("world.openbeautyfacts.org", uri.Host);
        Assert.Contains("categories_tags_en=perfumes", uri.Query);
        Assert.Contains("page_size=1000", uri.Query);
        Assert.Contains("last_modified_t=%3E" + Now.ToUnixTimeSeconds(), uri.Query);
        Assert.DoesNotContain("last_modified_t=%3E", OpenBeautyFactsSource.RequestFor(null, 10).Query);
        Assert.DoesNotContain('@', OpenSourceHttp.UserAgent);
    }

    [Fact]
    public void Only_listed_sources_run_and_open_beauty_facts_is_not_listed_by_default()
    {
        var options = new SourceSyncOptions();
        Assert.True(options.IsListed("wikidata"));
        Assert.False(options.IsListed("obf"));
        options.Sources = ["obf"];
        Assert.True(options.IsListed("obf"));
        Assert.False(options.IsListed("wikidata"));
    }
}

public sealed class CsvImportRulesTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 20, 3, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_good_file_gives_one_record_per_row_with_a_stable_id()
    {
        var csv = "name,brand,year,licence,author,sourceUrl,photoUrl\r\n" +
                  "Nuit d'Or,Maison Test,2019,CC BY-SA 4.0,Jane,https://example.org/p/1,https://example.org/p/1.jpg\r\n" +
                  "\"Rose, Noire\",\"Maison \"\"Test\"\"\",,CC0,,,\r\n\r\n";
        var r = CsvCatalogImport.Parse("shop-one", csv, Now);
        Assert.True(r.Ok);
        Assert.Equal(2, r.Rows);
        Assert.Equal(0, r.Skipped);
        Assert.Equal("csv:shop-one", r.Records[0].Source);
        Assert.Equal(2019, r.Records[0].Year);
        Assert.Equal("Rose, Noire", r.Records[1].Name);
        Assert.Equal("Maison \"Test\"", r.Records[1].Brand);
        Assert.Equal(CsvCatalogImport.IdFor("Maison Test", "Nuit d'Or"), r.Records[0].SourceId);
        Assert.NotEqual(r.Records[0].SourceId, r.Records[1].SourceId);
        Assert.Matches("^c[0-9a-f]{24}$", r.Records[0].SourceId);
        Assert.NotNull(r.Records[0].Photo);
        Assert.Null(r.Records[1].Photo);
    }

    [Theory]
    [InlineData("shop-one", "", "empty")]
    [InlineData("shop-one", "name,brand\n\"open,quote\n", "quotes")]
    [InlineData("shop-one", "name,brand\nA\u0000B,C\n", "control_chars")]
    [InlineData("shop-one", "name,brand\nA\tB,C\n", "control_chars")]
    [InlineData("shop-one", "name,brand\nA\u202EB,C\n", "control_chars")]
    [InlineData("shop-one", "name,licence\nA,CC0\n", "header")]
    [InlineData("shop-one", "name,brand,price\nA,B,3\n", "header")]
    [InlineData("shop-one", "name,brand,name\nA,B,C\n", "header")]
    [InlineData("Bad Label", "name,brand\nA,B\n", "label")]
    [InlineData("-x", "name,brand\nA,B\n", "label")]
    [InlineData("csv:x", "name,brand\nA,B\n", "label")]
    public void A_bad_file_or_label_is_refused_as_a_whole(string label, string csv, string error)
    {
        var r = CsvCatalogImport.Parse(label, csv, Now);
        Assert.False(r.Ok);
        Assert.Equal(error, r.Error);
        Assert.Empty(r.Records);
    }

    [Fact]
    public void Size_and_row_limits_hold()
    {
        var rows = string.Concat(Enumerable.Range(0, 2001).Select(i => $"N{i},B,CC0\n"));
        Assert.Equal("too_many_rows", CsvCatalogImport.Parse("x", "name,brand,licence\n" + rows, Now).Error);
        var ok = string.Concat(Enumerable.Range(0, 2000).Select(i => $"N{i},B,CC0\n"));
        Assert.True(CsvCatalogImport.Parse("x", "name,brand,licence\n" + ok, Now).Ok);
        Assert.Equal("too_large", CsvCatalogImport.Parse("x", "name,brand\n" + new string('a', CsvCatalogImport.MaxBytes), Now).Error);
    }

    [Theory]
    [InlineData("=HYPERLINK(\"http://evil\")", "Maison", "formula")]
    [InlineData("+1+1", "Maison", "formula")]
    [InlineData("-2+3", "Maison", "formula")]
    [InlineData("@SUM(A1)", "Maison", "formula")]
    [InlineData("  =cmd|' /C calc'!A0", "Maison", "formula")]
    [InlineData("Fine", "=1+1", "formula")]
    public void Cells_that_start_like_a_formula_are_refused_row_by_row(string name, string brand, string reason)
    {
        var r = CsvCatalogImport.Parse("x", $"name,brand,licence\n\"{name.Replace("\"", "\"\"")}\",\"{brand}\",CC0\nGood,Maison,CC0\n", Now);
        Assert.True(r.Ok);
        Assert.Single(r.Records);
        Assert.Equal(new CsvRowIssue(2, reason), r.Issues.Single());
        Assert.Equal(1, r.Skipped);
    }

    [Fact]
    public void Rows_with_a_missing_licence_a_bad_year_or_the_wrong_column_count_are_reported_with_their_line()
    {
        var r = CsvCatalogImport.Parse("x", "name,brand,year,licence\nA,B,2000,\nC,D,abc,CC0\nE,F\nG,H,2001,CC0\n", Now);
        Assert.Equal([new CsvRowIssue(2, "licence"), new CsvRowIssue(3, "year"), new CsvRowIssue(4, "columns")], r.Issues);
        Assert.Single(r.Records);
        Assert.Equal(4, r.Rows);
        Assert.Equal(3, r.Skipped);
    }

    [Fact]
    public void The_permission_marker_only_works_when_the_admin_confirmed_it_and_only_for_csv_sources()
    {
        var row = new CandidateRecord("Name", "Brand", 2020, "csv:shop-one", "c1", "permission", "Shop", Now, new CandidatePhoto("https://example.org/p.jpg", "permission", null, "https://example.org/p"), null);
        Assert.Equal(CandidateVerdict.BadLicence, CandidateRules.Check(row, Now).Verdict);
        var (verdict, clean) = CandidateRules.Check(row, Now, allowPermission: true);
        Assert.Equal(CandidateVerdict.Ok, verdict);
        Assert.Equal(("Permission", "Permission"), (clean!.Licence, clean.Photo!.Licence));
        // an open source cannot use it, whatever the flag says
        Assert.Equal(CandidateVerdict.BadLicence, CandidateRules.Check(row with { Source = "wikidata" }, Now, allowPermission: true).Verdict);
        // and other non-open licences stay refused
        Assert.Equal(CandidateVerdict.BadLicence, CandidateRules.Check(row with { Licence = "CC BY-NC 4.0" }, Now, allowPermission: true).Verdict);
    }
}

public sealed class CsvImportApiTests(ApiFixture api) : IClassFixture<ApiFixture>
{
    private static string Suffix() => CatalogStagingTests.Suffix();

    private static HttpRequestMessage Upload(string csv, string label, string? password, bool permission = false, string? file = "import.csv", string method = "POST")
    {
        var form = new MultipartFormDataContent { { new StringContent(label), "label" } };
        if (password is not null) form.Add(new StringContent(password), "password");
        if (permission) form.Add(new StringContent("true"), "permission");
        if (file is not null) form.Add(new ByteArrayContent(Encoding.UTF8.GetBytes(csv)), "file", file);
        return new HttpRequestMessage(new HttpMethod(method), "/api/v1/admin/catalog-staging/import") { Content = form };
    }

    private async Task<TestUser> AdminAsync() => await AdminHelpers.MakeAdminAsync(api, await TestUsers.SignedInAsync(api));

    [Fact]
    public async Task Visitors_ordinary_users_and_wrong_passwords_are_refused_and_nothing_is_staged()
    {
        var brand = "Import House " + Suffix();
        var csv = $"name,brand,licence\nSecret,{brand},CC0\n";
        Assert.Equal(HttpStatusCode.Unauthorized, (await TestUsers.NewClient(api).SendAsync(Upload(csv, "shop-one", "x"))).StatusCode);
        var user = await TestUsers.SignedInAsync(api);
        Assert.Equal(HttpStatusCode.Forbidden, (await user.Client.SendAsync(Upload(csv, "shop-one", user.Password))).StatusCode);
        var admin = await AdminAsync();
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.Client.SendAsync(Upload(csv, "shop-one", "wrong"))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.Client.SendAsync(Upload(csv, "shop-one", null))).StatusCode);

        await using var scope = api.Factory.Services.CreateAsyncScope();
        Assert.False(await scope.ServiceProvider.GetRequiredService<CatalogDb>().StagedCandidates.AnyAsync(s => s.Brand == brand));
    }

    [Fact]
    public async Task A_good_file_stages_pending_rows_under_the_csv_source_and_writes_the_audit_log_without_the_file()
    {
        var brand = "Import House " + Suffix();
        var admin = await AdminAsync();
        var csv = $"name,brand,year,licence,author,sourceUrl\nAlpha {brand},{brand},2001,CC BY 4.0,Jane,https://example.org/a\nBeta,{brand},,permission,,\n";

        // without the confirmation the "permission" row is invalid, the open one is staged
        var first = await admin.Client.SendAsync(Upload(csv, "shop-one", admin.Password));
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        var body = await AdminHelpers.Json(first);
        Assert.Equal((2, 1, 1), (body.GetProperty("rows").GetInt32(), body.GetProperty("added").GetInt32(), body.GetProperty("invalid").GetInt32()));

        // with it, the same file adds the second row and sees the first as a duplicate
        var second = await AdminHelpers.Json(await admin.Client.SendAsync(Upload(csv, "shop-one", admin.Password, permission: true)));
        Assert.Equal((1, 1, 0), (second.GetProperty("added").GetInt32(), second.GetProperty("duplicates").GetInt32(), second.GetProperty("invalid").GetInt32()));

        await using (var scope = api.Factory.Services.CreateAsyncScope())
        {
            var rows = await scope.ServiceProvider.GetRequiredService<CatalogDb>().StagedCandidates.AsNoTracking().Where(s => s.Brand == brand).ToListAsync();
            Assert.Equal(2, rows.Count);
            Assert.All(rows, r => Assert.Equal(("csv:shop-one", StagingStatus.Pending), (r.Source, r.Status)));
            Assert.Equal("Permission", rows.Single(r => r.Name == "Beta").Licence);
            Assert.Equal("CC BY", rows.Single(r => r.Name != "Beta").Licence);
            Assert.False(await scope.ServiceProvider.GetRequiredService<CatalogDb>().Fragrances.AnyAsync(f => f.House == brand)); // never published by itself
        }

        var audit = (await AdminHelpers.Json(await admin.Client.GetAsync("/api/v1/admin/audit"))).GetProperty("items").EnumerateArray().First(a => a.GetProperty("action").GetString() == "staging.import");
        Assert.Equal("csv:shop-one", audit.GetProperty("targetId").GetString());
        Assert.DoesNotContain(brand, audit.ToString());
        Assert.DoesNotContain(admin.Password, audit.ToString());
    }

    [Fact]
    public async Task A_staged_csv_row_can_be_approved_like_any_other()
    {
        var brand = "Import House " + Suffix();
        var admin = await AdminAsync();
        Assert.Equal(HttpStatusCode.OK, (await admin.Client.SendAsync(Upload($"name,brand,licence\nGamma,{brand},CC0\n", "shop-two", admin.Password))).StatusCode);
        Guid id;
        await using (var scope = api.Factory.Services.CreateAsyncScope())
            id = (await scope.ServiceProvider.GetRequiredService<CatalogDb>().StagedCandidates.AsNoTracking().SingleAsync(s => s.Brand == brand)).Id;
        var approve = await AdminHelpers.Post(admin, $"/api/v1/admin/catalog-staging/{id}/approve", new { password = admin.Password });
        Assert.Equal(HttpStatusCode.OK, approve.StatusCode);
    }

    [Fact]
    public async Task Bad_files_and_bad_forms_are_refused_with_a_400_family_answer()
    {
        var admin = await AdminAsync();
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.Client.SendAsync(Upload("name,brand\nA,B\n", "Bad Label", admin.Password))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.Client.SendAsync(Upload("name,brand\nA\u0000,B\n", "shop-one", admin.Password))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.Client.SendAsync(Upload("nothing,here\nA,B\n", "shop-one", admin.Password))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.Client.SendAsync(Upload("", "shop-one", admin.Password))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.Client.SendAsync(Upload("x", "shop-one", admin.Password, file: null))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.Client.SendAsync(Upload(new string('a', 1024 * 1024 + 1), "shop-one", admin.Password))).StatusCode);
        Assert.Equal(HttpStatusCode.UnsupportedMediaType, (await AdminHelpers.Post(admin, "/api/v1/admin/catalog-staging/import", new { password = admin.Password })).StatusCode);
        var tooMany = "name,brand,licence\n" + string.Concat(Enumerable.Range(0, 2001).Select(i => $"N{i},B,CC0\n"));
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.Client.SendAsync(Upload(tooMany, "shop-one", admin.Password))).StatusCode);
        // invalid UTF-8
        var form = new MultipartFormDataContent { { new StringContent("shop-one"), "label" }, { new StringContent(admin.Password), "password" }, { new ByteArrayContent([0xFF, 0xFE, 0xFA]), "file", "x.csv" } };
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.Client.PostAsync("/api/v1/admin/catalog-staging/import", form)).StatusCode);
    }

    [Fact]
    public async Task Rows_with_formulas_are_reported_and_a_rejected_record_is_not_brought_back()
    {
        var brand = "Import House " + Suffix();
        var admin = await AdminAsync();
        var csv = $"name,brand,licence\n=1+1,{brand},CC0\nDelta,{brand},CC0\n";
        var body = await AdminHelpers.Json(await admin.Client.SendAsync(Upload(csv, "shop-three", admin.Password)));
        Assert.Equal((1, 1), (body.GetProperty("added").GetInt32(), body.GetProperty("invalid").GetInt32()));
        var issue = body.GetProperty("issues").EnumerateArray().Single();
        Assert.Equal((2, "formula"), (issue.GetProperty("line").GetInt32(), issue.GetProperty("reason").GetString()));

        Guid id;
        await using (var scope = api.Factory.Services.CreateAsyncScope())
            id = (await scope.ServiceProvider.GetRequiredService<CatalogDb>().StagedCandidates.AsNoTracking().SingleAsync(s => s.Brand == brand)).Id;
        Assert.Equal(HttpStatusCode.NoContent, (await AdminHelpers.Post(admin, $"/api/v1/admin/catalog-staging/{id}/reject", new { password = admin.Password })).StatusCode);
        var again = await AdminHelpers.Json(await admin.Client.SendAsync(Upload(csv, "shop-three", admin.Password)));
        Assert.Equal((0, 1), (again.GetProperty("added").GetInt32(), again.GetProperty("blocked").GetInt32()));
    }
}
