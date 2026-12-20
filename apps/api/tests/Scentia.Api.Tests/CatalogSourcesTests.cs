using System.Net;
using System.Net.Http.Json;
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

/// <summary>Rules and parsers of the open-data import (F10). Fixtures only: nothing here may reach the network.</summary>
public sealed class CatalogSourceRulesTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 20, 3, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("CC0", "CC0")]
    [InlineData("CC0 1.0", "CC0")]
    [InlineData("cc-zero", "CC0")]
    [InlineData("CC BY 4.0", "CC BY")]
    [InlineData("CC-BY-3.0-de", "CC BY")]
    [InlineData("CC BY-SA 4.0", "CC BY-SA")]
    [InlineData("cc-by-sa-2.5", "CC BY-SA")]
    [InlineData("Public domain", "Public domain")]
    [InlineData("PD", "Public domain")]
    [InlineData("ODbL", "ODbL")]
    [InlineData("ODbL 1.0", "ODbL")]
    [InlineData("CC BY-NC 4.0", null)]
    [InlineData("CC BY-ND 4.0", null)]
    [InlineData("CC BY-NC-SA 4.0", null)]
    [InlineData("CC BY 4.0 NC", null)]
    [InlineData("All rights reserved", null)]
    [InlineData("GFDL", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void Only_the_allow_listed_licences_pass(string? input, string? expected) => Assert.Equal(expected, LicenceRules.Canonical(input));

    private static CandidateRecord Record(string name = "Night Bloom", string brand = "Test House", string licence = "CC0", int? year = 2001, CandidatePhoto? photo = null, string id = "Q1") =>
        new(name, brand, year, "wikidata", id, licence, "Wikidata contributors", Now, photo, "https://www.wikidata.org/wiki/" + id);

    [Fact]
    public void A_record_needs_a_name_a_brand_an_allowed_licence_a_safe_id_and_a_sane_year()
    {
        Assert.Equal(CandidateVerdict.Ok, CandidateRules.Check(Record(), Now).Verdict);
        Assert.Equal(CandidateVerdict.MissingName, CandidateRules.Check(Record(name: "  "), Now).Verdict);
        Assert.Equal(CandidateVerdict.MissingName, CandidateRules.Check(Record(name: "!!!"), Now).Verdict);
        Assert.Equal(CandidateVerdict.MissingBrand, CandidateRules.Check(Record(brand: ""), Now).Verdict);
        Assert.Equal(CandidateVerdict.BadLicence, CandidateRules.Check(Record(licence: "CC BY-NC 4.0"), Now).Verdict);
        Assert.Equal(CandidateVerdict.BadYear, CandidateRules.Check(Record(year: 1), Now).Verdict);
        Assert.Equal(CandidateVerdict.BadYear, CandidateRules.Check(Record(year: 2200), Now).Verdict);
        Assert.Equal(CandidateVerdict.BadSource, CandidateRules.Check(Record(id: "Q1; DROP TABLE x"), Now).Verdict);
    }

    [Fact]
    public void A_photo_is_kept_only_with_licence_author_and_page_and_https()
    {
        CandidatePhoto Photo(string url = "https://upload.wikimedia.org/a.jpg", string licence = "CC BY-SA 4.0", string? author = "Jane Doe", string? page = "https://commons.wikimedia.org/wiki/File:A.jpg") =>
            new(url, licence, author, page);
        Assert.Equal("CC BY-SA", CandidateRules.CleanPhoto(Photo())!.Licence);
        Assert.Null(CandidateRules.CleanPhoto(Photo(author: null)));
        Assert.Null(CandidateRules.CleanPhoto(Photo(licence: "CC BY-NC 4.0")));
        Assert.Null(CandidateRules.CleanPhoto(Photo(url: "http://upload.wikimedia.org/a.jpg")));
        Assert.Null(CandidateRules.CleanPhoto(Photo(url: "javascript:alert(1)")));
        Assert.Null(CandidateRules.CleanPhoto(Photo(page: null)));
        // CC0 and public domain do not require an author.
        Assert.NotNull(CandidateRules.CleanPhoto(Photo(licence: "CC0", author: null)));
        // A bad photo never rejects the record; it only loses the photo.
        var (verdict, clean) = CandidateRules.Check(Record(photo: Photo(author: null)), Now);
        Assert.Equal(CandidateVerdict.Ok, verdict);
        Assert.Null(clean!.Photo);
    }

    private const string SparqlFixture = """
        {"head":{"vars":["item","itemLabel","brandLabel","inception","image","modified"]},
         "results":{"bindings":[
          {"item":{"type":"uri","value":"http://www.wikidata.org/entity/Q111"},"itemLabel":{"value":"Alpha Night"},"brandLabel":{"value":"Test House"},
           "inception":{"value":"1999-05-01T00:00:00Z"},"image":{"value":"http://commons.wikimedia.org/wiki/Special:FilePath/Alpha_Night.jpg"},"modified":{"value":"2026-12-01T10:00:00Z"}},
          {"item":{"value":"http://www.wikidata.org/entity/Q111"},"itemLabel":{"value":"Alpha Night"},"brandLabel":{"value":"Test House"},"image":{"value":"http://commons.wikimedia.org/wiki/Special:FilePath/Second.jpg"}},
          {"item":{"value":"http://www.wikidata.org/entity/Q222"},"itemLabel":{"value":"Q222"},"brandLabel":{"value":"Test House"}},
          {"item":{"value":"http://www.wikidata.org/entity/Q333"},"itemLabel":{"value":"No Brand"}},
          {"item":{"value":"http://evil.example/entity/Q444"},"itemLabel":{"value":"Foreign"},"brandLabel":{"value":"Test House"}},
          {"item":{"value":"http://www.wikidata.org/entity/Q555"},"itemLabel":{"value":"Bad Year"},"brandLabel":{"value":"Test House"},"inception":{"value":"0001-01-01T00:00:00Z"},"image":{"value":"http://example.com/x.jpg"}},
          "not an object", {"item":42}
         ]}}
        """;

    [Fact]
    public void Wikidata_rows_are_read_defensively()
    {
        var items = WikidataParser.Parse(SparqlFixture);
        Assert.Equal(["Q111", "Q555"], items.Select(i => i.QId));
        var first = items[0];
        Assert.Equal(("Alpha Night", "Test House", 1999, "Alpha Night.jpg"), (first.Name, first.Brand, first.Year, first.ImageFile));
        Assert.Equal(new DateTimeOffset(2026, 12, 1, 10, 0, 0, TimeSpan.Zero), first.Modified);
        Assert.Null(items[1].Year);      // year 0001 is not believable
        Assert.Null(items[1].ImageFile); // not a Commons FilePath address
        Assert.Empty(WikidataParser.Parse("not json"));
        Assert.Empty(WikidataParser.Parse("{}"));
        Assert.Empty(WikidataParser.Parse("""{"results":{"bindings":"x"}}"""));
    }

    private const string CommonsFixture = """
        {"batchcomplete":"","query":{"pages":{
          "100":{"title":"File:Alpha Night.jpg","imageinfo":[{"thumburl":"https://upload.wikimedia.org/thumb/a/800px-Alpha_Night.jpg","url":"https://upload.wikimedia.org/a/Alpha_Night.jpg",
            "descriptionurl":"https://commons.wikimedia.org/wiki/File:Alpha_Night.jpg",
            "extmetadata":{"LicenseShortName":{"value":"CC BY-SA 4.0"},"Artist":{"value":"<a href=\"//commons.wikimedia.org/wiki/User:Jane\">Jane &amp; Co</a><script>alert(1)</script>"}}}]},
          "101":{"title":"File:Nc Photo.jpg","imageinfo":[{"url":"https://upload.wikimedia.org/n.jpg","descriptionurl":"https://commons.wikimedia.org/wiki/File:Nc_Photo.jpg",
            "extmetadata":{"LicenseShortName":{"value":"CC BY-NC 4.0"},"Artist":{"value":"Someone"}}}]},
          "-1":{"title":"File:Gone.jpg","missing":""},
          "102":{"title":"File:No Licence.jpg","imageinfo":[{"url":"https://upload.wikimedia.org/z.jpg","descriptionurl":"https://commons.wikimedia.org/wiki/File:No_Licence.jpg"}]}
        }}}
        """;

    [Fact]
    public void Commons_answers_give_licence_author_and_addresses_and_html_is_stripped()
    {
        var files = CommonsParser.Parse(CommonsFixture);
        Assert.Equal(3, files.Count);
        var alpha = files["File:Alpha Night.jpg"];
        Assert.Equal("CC BY-SA 4.0", alpha.Licence);
        Assert.Equal("Jane & Co" + "alert(1)", alpha.Author); // tags removed; what is left is plain text and is only ever rendered as text
        Assert.StartsWith("https://upload.wikimedia.org/thumb/", alpha.Url);
        Assert.Null(files["File:No Licence.jpg"].Licence);
        Assert.Empty(CommonsParser.Parse("[]"));
        Assert.Empty(CommonsParser.Parse("nope"));
    }

    [Fact]
    public void Requests_are_polite_bounded_and_carry_no_personal_data()
    {
        Assert.DoesNotContain('@', OpenSourceHttp.UserAgent);
        Assert.StartsWith("ScentiaBot/", OpenSourceHttp.UserAgent);
        Assert.Throws<ArgumentException>(() => WikidataSource.QueryFor("Q1 . } DROP", null, 10));
        var q = WikidataSource.QueryFor("Q131746", Now, 5000);
        Assert.Contains("LIMIT 1000", q);
        Assert.Contains("2026-12-20T03:00:00Z", q);
        Assert.DoesNotContain("FILTER", WikidataSource.QueryFor("Q131746", null, 10));
        var uri = CommonsClient.RequestFor(["A b.jpg", "x|y.jpg"]);
        Assert.Equal("commons.wikimedia.org", uri.Host);
        Assert.DoesNotContain("x|y", uri.Query);
    }

    /// <summary>Answers from memory so the source can be tested end to end without a network.</summary>
    private sealed class CannedHandler(Func<Uri, string> answer, List<Uri> seen) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            seen.Add(request.RequestUri!);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(answer(request.RequestUri!)) });
        }
    }

    [Fact]
    public async Task The_wikidata_source_adds_a_photo_only_when_its_licence_is_allowed()
    {
        var seen = new List<Uri>();
        var handler = new CannedHandler(uri => uri.Host switch
        {
            "query.wikidata.org" => SparqlFixture.Replace("http://example.com/x.jpg", "http://commons.wikimedia.org/wiki/Special:FilePath/Nc_Photo.jpg"),
            "commons.wikimedia.org" => CommonsFixture,
            _ => throw new InvalidOperationException("Unexpected host " + uri.Host),
        }, seen);
        var options = Options.Create(new SourceSyncOptions { MinIntervalMs = 0 });
        var gate = new OpenSourceGate(options, TimeProvider.System);
        var commons = new CommonsClient(new HttpClient(handler), gate);
        var source = new WikidataSource(new HttpClient(handler), commons, gate, options, TimeProvider.System);

        var batch = await source.FetchChangedSinceAsync(null, 500, CancellationToken.None);

        Assert.Equal(["Q111", "Q555"], batch.Records.Select(r => r.SourceId));
        var alpha = batch.Records[0];
        Assert.Equal(("wikidata", "CC0"), (alpha.Source, alpha.Licence));
        Assert.Equal("CC BY-SA 4.0", alpha.Photo!.Licence);
        Assert.Equal("https://commons.wikimedia.org/wiki/File:Alpha_Night.jpg", alpha.Photo.SourceUrl);
        Assert.Null(batch.Records[1].Photo); // its file is CC BY-NC
        Assert.All(seen, u => Assert.Equal("https", u.Scheme));
        Assert.NotNull(batch.NextCursor);
    }
}

public sealed class CatalogStagingTests(ApiFixture api) : IClassFixture<ApiFixture>
{
    internal static string Suffix() => string.Concat(Guid.NewGuid().ToString("n")[..10].Select(c => (char)('a' + c % 26)));

    internal static CandidateRecord Candidate(string brand, string name, string? id = null, string licence = "CC0", CandidatePhoto? photo = null, string source = "wikidata") =>
        new(name, brand, 2005, source, id ?? "Q" + Random.Shared.NextInt64(1_000_000, 99_999_999), licence, "Wikidata contributors", DateTimeOffset.UtcNow, photo, "https://www.wikidata.org/wiki/Q1");

    private async Task<T> WithAsync<T>(Func<CatalogStaging, CatalogDb, Task<T>> body)
    {
        await using var scope = api.Factory.Services.CreateAsyncScope();
        return await body(scope.ServiceProvider.GetRequiredService<CatalogStaging>(), scope.ServiceProvider.GetRequiredService<CatalogDb>());
    }

    [Fact]
    public async Task Import_writes_pending_rows_only_and_never_a_catalog_fragrance()
    {
        var brand = "Stage House " + Suffix();
        var result = await WithAsync(async (staging, db) =>
        {
            var r = await staging.IngestAsync([Candidate(brand, "Alpha"), Candidate(brand, "Beta")], default);
            Assert.Equal(2, await db.StagedCandidates.CountAsync(s => s.Brand == brand && s.Status == StagingStatus.Pending));
            Assert.False(await db.Fragrances.AnyAsync(f => f.House == brand));
            Assert.False(await db.FragrancesV2.AnyAsync(f => f.BrandId == TextNormalizer.Slugify(brand)));
            return r;
        });
        Assert.Equal(new IngestResult(2, 0, 0, 0), result);
    }

    [Fact]
    public async Task Duplicates_are_found_by_source_id_then_by_normalised_brand_and_name_and_against_the_catalog()
    {
        var brand = "Dup House " + Suffix();
        await WithAsync(async (staging, db) =>
        {
            Assert.Equal(1, (await staging.IngestAsync([Candidate(brand, "Rose Noir", "Q7001")], default)).Added);
            // same source id, new name
            Assert.Equal(1, (await staging.IngestAsync([Candidate(brand, "Rose Noir Renamed", "Q7001")], default)).Duplicates);
            // other source id, same name with accents, case and punctuation
            Assert.Equal(1, (await staging.IngestAsync([Candidate(brand.ToUpperInvariant(), "rose-NOİR", "Q7002")], default)).Duplicates);
            // same batch twice
            Assert.Equal(new IngestResult(1, 1, 0, 0), await staging.IngestAsync([Candidate(brand, "Gamma", "Q7003"), Candidate(brand, "Gamma", "Q7004")], default));

            // already in the catalog
            var now = DateTimeOffset.UtcNow;
            var id = FragranceFactory.IdFor(brand, "Existing");
            db.Fragrances.Add(new Fragrance { Id = id, Name = "Existing", House = brand, HouseSlug = TextNormalizer.Slugify(brand), CreatedAt = now, UpdatedAt = now });
            await db.SaveChangesAsync();
            Assert.Equal(1, (await staging.IngestAsync([Candidate(brand, "Existing", "Q7005")], default)).Duplicates);
            Assert.Equal(1, await db.StagedCandidates.CountAsync(s => s.Brand == brand && s.Name == "Rose Noir"));
            return 0;
        });
    }

    [Fact]
    public async Task Bad_licences_and_missing_fields_are_counted_and_not_stored()
    {
        var brand = "Bad House " + Suffix();
        await WithAsync(async (staging, db) =>
        {
            var r = await staging.IngestAsync([
                Candidate(brand, "NC", licence: "CC BY-NC 4.0"), Candidate(brand, "Unknown", licence: "all rights reserved"),
                Candidate("", "No brand"), Candidate(brand, ""), Candidate(brand, "Fine", licence: "CC BY-SA 4.0")], default);
            Assert.Equal(new IngestResult(1, 0, 0, 4), r);
            var row = await db.StagedCandidates.SingleAsync(s => s.Brand == brand);
            Assert.Equal(("Fine", "CC BY-SA"), (row.Name, row.Licence));
            return 0;
        });
    }

    private sealed class FakeSource(string id, Func<DateTimeOffset?, CandidateBatch> fetch) : ICatalogSource
    {
        public string Id => id;
        public DateTimeOffset? SeenSince;
        public int Calls;

        public Task<CandidateBatch> FetchChangedSinceAsync(DateTimeOffset? since, int limit, CancellationToken ct)
        {
            Calls++;
            SeenSince = since;
            return Task.FromResult(fetch(since));
        }
    }

    private Task<int> RunJobAsync(bool enabled, ICatalogSource[] sources) => WithAsync(async (staging, db) =>
        await new CatalogSourceSync(db, staging, sources, Options.Create(new SourceSyncOptions { Enabled = enabled, Sources = sources.Select(x => x.Id).ToArray() }), NullLogger<CatalogSourceSync>.Instance)
            .RunAsync(DateTimeOffset.UtcNow, default));

    [Fact]
    public async Task The_nightly_job_is_off_by_default_and_when_on_writes_to_staging_only()
    {
        Assert.Equal("catalog-source-sync", new CatalogSourceSync(null!, null!, [], Options.Create(new SourceSyncOptions()), NullLogger<CatalogSourceSync>.Instance).Name);
        Assert.False(new SourceSyncOptions().Enabled);
        await using (var scope = api.Factory.Services.CreateAsyncScope())
        {
            Assert.False(scope.ServiceProvider.GetRequiredService<IOptions<SourceSyncOptions>>().Value.Enabled);
            Assert.Contains(scope.ServiceProvider.GetServices<IRetentionTask>(), t => t.Name == "catalog-source-sync");
        }

        var brand = "Sync House " + Suffix();
        var sourceId = "fake" + Suffix()[..4];
        var cursor = new DateTimeOffset(2026, 12, 19, 0, 0, 0, TimeSpan.Zero);
        var source = new FakeSource(sourceId, _ => new CandidateBatch([Candidate(brand, "Nightly", source: sourceId), Candidate(brand, "Other source", source: "someone-else")], cursor));

        Assert.Equal(0, await RunJobAsync(false, [source]));
        Assert.Equal(0, source.Calls);

        Assert.Equal(1, await RunJobAsync(true, [source])); // the row labelled with another source is ignored
        await WithAsync(async (_, db) =>
        {
            Assert.Equal(1, await db.StagedCandidates.CountAsync(s => s.Brand == brand && s.Status == StagingStatus.Pending));
            Assert.False(await db.Fragrances.AnyAsync(f => f.House == brand));
            Assert.Equal(cursor, (await db.SourceSyncStates.SingleAsync(s => s.Source == sourceId)).Cursor);
            return 0;
        });

        await RunJobAsync(true, [source]);
        Assert.Equal(cursor, source.SeenSince); // the next night continues where the last one stopped
    }

    [Fact]
    public async Task One_failing_source_does_not_stop_the_others_or_leave_half_a_batch()
    {
        var brand = "Resilient House " + Suffix();
        var broken = new FakeSource("broken", _ => throw new HttpRequestException("503"));
        var good = new FakeSource("good" + Suffix()[..3], _ => new CandidateBatch([Candidate(brand, "Still works", source: "wikidata")], null));
        // the good source labels rows "wikidata", so it only stores them when its own id matches: use the same id
        var same = new FakeSource("wikidata", _ => new CandidateBatch([Candidate(brand, "Still works")], null));
        Assert.Equal(1, await RunJobAsync(true, [broken, good, same]));
        await WithAsync(async (_, db) =>
        {
            Assert.Equal(1, await db.StagedCandidates.CountAsync(s => s.Brand == brand));
            Assert.False(await db.SourceSyncStates.AnyAsync(s => s.Source == "broken"));
            return 0;
        });
    }
}

public sealed class CatalogStagingAdminTests(ApiFixture api) : IClassFixture<ApiFixture>
{
    private async Task<(TestUser Admin, Guid Id, string Brand, string Name)> QueuedAsync(CandidatePhoto? photo = null)
    {
        var brand = "Review House " + CatalogStagingTests.Suffix();
        var name = "Queued " + CatalogStagingTests.Suffix();
        await using var scope = api.Factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<CatalogStaging>().IngestAsync([CatalogStagingTests.Candidate(brand, name, photo: photo)], default);
        var id = (await scope.ServiceProvider.GetRequiredService<CatalogDb>().StagedCandidates.AsNoTracking().SingleAsync(s => s.Brand == brand)).Id;
        return (await AdminHelpers.MakeAdminAsync(api, await TestUsers.SignedInAsync(api)), id, brand, name);
    }

    [Fact]
    public async Task Every_route_refuses_visitors_and_ordinary_users_and_wrong_passwords()
    {
        var (admin, id, _, _) = await QueuedAsync();
        var anonymous = TestUsers.NewClient(api);
        var user = await TestUsers.SignedInAsync(api);
        (HttpMethod Method, string Url)[] routes =
        [
            (HttpMethod.Get, "/api/v1/admin/catalog-staging"), (HttpMethod.Post, $"/api/v1/admin/catalog-staging/{id}/approve"), (HttpMethod.Post, $"/api/v1/admin/catalog-staging/{id}/reject"),
        ];
        foreach (var (method, url) in routes)
        {
            HttpRequestMessage Request() => new(method, url) { Content = method == HttpMethod.Get ? null : JsonContent.Create(new { password = "x" }) };
            Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.SendAsync(Request())).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await user.Client.SendAsync(Request())).StatusCode);
        }

        // wrong password, missing password and an empty body all fail the same way and change nothing
        Assert.Equal(HttpStatusCode.Forbidden, (await AdminHelpers.Post(admin, $"/api/v1/admin/catalog-staging/{id}/approve", new { password = "wrong" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await AdminHelpers.Post(admin, $"/api/v1/admin/catalog-staging/{id}/approve", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await AdminHelpers.Post(admin, $"/api/v1/admin/catalog-staging/{id}/reject", new { password = "wrong" })).StatusCode);
        var pending = await AdminHelpers.Json(await admin.Client.GetAsync("/api/v1/admin/catalog-staging?status=pending"));
        Assert.Contains(pending.GetProperty("items").EnumerateArray(), r => r.GetProperty("id").GetGuid() == id);
    }

    [Fact]
    public async Task The_list_is_paged_filtered_and_validates_its_input()
    {
        var (admin, id, brand, name) = await QueuedAsync();
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.Client.GetAsync("/api/v1/admin/catalog-staging?status=bogus")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.Client.GetAsync("/api/v1/admin/catalog-staging?page=0")).StatusCode);
        var all = await AdminHelpers.Json(await admin.Client.GetAsync("/api/v1/admin/catalog-staging?page=1"));
        Assert.Equal(25, all.GetProperty("pageSize").GetInt32());
        Assert.True(all.GetProperty("pending").GetInt32() >= 1);
        var row = (await AdminHelpers.Json(await admin.Client.GetAsync("/api/v1/admin/catalog-staging?status=pending&page=1"))).GetProperty("items").EnumerateArray().FirstOrDefault(r => r.GetProperty("id").GetGuid() == id);
        if (row.ValueKind == JsonValueKind.Undefined)
        {
            // Other tests may have queued more than one page of rows; find ours through the database instead.
            await using var scope = api.Factory.Services.CreateAsyncScope();
            var page = await scope.ServiceProvider.GetRequiredService<ICatalogStaging>().ListAsync("pending", 1, 100, default);
            Assert.Contains(page.Items, r => r.Id == id && r.Name == name && r.Brand == brand);
        }
        else
        {
            Assert.Equal(name, row.GetProperty("name").GetString());
            Assert.Equal("pending", row.GetProperty("status").GetString());
        }

        Assert.Empty((await AdminHelpers.Json(await admin.Client.GetAsync("/api/v1/admin/catalog-staging?status=approved&page=9999"))).GetProperty("items").EnumerateArray());
    }

    [Fact]
    public async Task Approving_makes_an_unreviewed_fragrance_with_provenance_and_photo_attribution_and_writes_the_audit_log()
    {
        var photo = new CandidatePhoto("https://upload.wikimedia.org/thumb/a/800px-Q.jpg", "CC BY-SA 4.0", "Jane Doe", "https://commons.wikimedia.org/wiki/File:Q.jpg");
        var (admin, id, brand, name) = await QueuedAsync(photo);
        var fragranceId = FragranceFactory.IdFor(brand, name);
        // not public before approval
        Assert.Equal(HttpStatusCode.NotFound, (await TestUsers.NewClient(api).GetAsync($"/api/v1/fragrances/{fragranceId}")).StatusCode);

        var response = await AdminHelpers.Post(admin, $"/api/v1/admin/catalog-staging/{id}/approve", new { password = admin.Password });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(fragranceId, (await AdminHelpers.Json(response)).GetProperty("fragranceId").GetString());

        var dto = await AdminHelpers.Json(await TestUsers.NewClient(api).GetAsync($"/api/v1/fragrances/{fragranceId}"));
        Assert.Equal(name, dto.GetProperty("name").GetString());
        Assert.Equal(0, dto.GetProperty("notes").GetProperty("top").GetArrayLength() + dto.GetProperty("notes").GetProperty("heart").GetArrayLength() + dto.GetProperty("notes").GetProperty("base").GetArrayLength());
        var shown = dto.GetProperty("photo");
        Assert.Equal("Jane Doe", shown.GetProperty("author").GetString());
        Assert.Equal("CC BY-SA", shown.GetProperty("licence").GetString());
        Assert.Equal("https://commons.wikimedia.org/wiki/File:Q.jpg", shown.GetProperty("sourceUrl").GetString());
        Assert.Equal("https://upload.wikimedia.org/thumb/a/800px-Q.jpg", shown.GetProperty("url").GetString());
        var source = dto.GetProperty("sources").EnumerateArray().Single();
        Assert.Equal(("wikidata", "CC0"), (source.GetProperty("source").GetString(), source.GetProperty("license").GetString()));

        await using (var scope = api.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CatalogDb>();
            Assert.Equal(RecordStatus.Draft, (await db.FragrancesV2.SingleAsync(f => f.Id == fragranceId)).Status); // unreviewed
            Assert.Contains(await db.Provenances.Where(p => p.EntityId == fragranceId).Select(p => p.Field).ToListAsync(), f => f == "photo");
            Assert.Contains(await db.Provenances.Where(p => p.EntityId == fragranceId).Select(p => p.Field).ToListAsync(), f => f == "name");
            var row = await db.StagedCandidates.SingleAsync(s => s.Id == id);
            Assert.Equal((StagingStatus.Approved, fragranceId), (row.Status, row.FragranceId));
        }

        // deciding twice is a conflict, and the audit log names the decision
        Assert.Equal(HttpStatusCode.Conflict, (await AdminHelpers.Post(admin, $"/api/v1/admin/catalog-staging/{id}/approve", new { password = admin.Password })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await AdminHelpers.Post(admin, $"/api/v1/admin/catalog-staging/{id}/reject", new { password = admin.Password })).StatusCode);
        var audit = (await AdminHelpers.Json(await admin.Client.GetAsync("/api/v1/admin/audit"))).GetProperty("items").EnumerateArray();
        Assert.Contains(audit, a => a.GetProperty("action").GetString() == "staging.approve" && a.GetProperty("targetId").GetString() == id.ToString());
    }

    [Fact]
    public async Task A_fragrance_without_a_photo_has_no_photo_field_value()
    {
        var (admin, id, brand, name) = await QueuedAsync();
        Assert.Equal(HttpStatusCode.OK, (await AdminHelpers.Post(admin, $"/api/v1/admin/catalog-staging/{id}/approve", new { password = admin.Password })).StatusCode);
        var dto = await AdminHelpers.Json(await TestUsers.NewClient(api).GetAsync($"/api/v1/fragrances/{FragranceFactory.IdFor(brand, name)}"));
        Assert.True(!dto.TryGetProperty("photo", out var photo) || photo.ValueKind == JsonValueKind.Null);
    }

    [Fact]
    public async Task Rejecting_is_remembered_so_the_same_record_is_not_imported_again()
    {
        var (admin, id, brand, name) = await QueuedAsync();
        Assert.Equal(HttpStatusCode.NoContent, (await AdminHelpers.Post(admin, $"/api/v1/admin/catalog-staging/{id}/reject", new { password = admin.Password })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await TestUsers.NewClient(api).GetAsync($"/api/v1/fragrances/{FragranceFactory.IdFor(brand, name)}")).StatusCode);

        await using var scope = api.Factory.Services.CreateAsyncScope();
        var staging = scope.ServiceProvider.GetRequiredService<CatalogStaging>();
        // same source id, and the same text from another source id
        Assert.Equal(new IngestResult(0, 0, 1, 0), await staging.IngestAsync([CatalogStagingTests.Candidate(brand, name, "Q424242")], default));
        Assert.Equal(new IngestResult(0, 0, 1, 0), await staging.IngestAsync([CatalogStagingTests.Candidate(brand, name)], default));
        Assert.Equal(1, await scope.ServiceProvider.GetRequiredService<CatalogDb>().StagedCandidates.CountAsync(s => s.Brand == brand));
        var audit = (await AdminHelpers.Json(await admin.Client.GetAsync("/api/v1/admin/audit"))).GetProperty("items").EnumerateArray();
        Assert.Contains(audit, a => a.GetProperty("action").GetString() == "staging.reject" && a.GetProperty("targetId").GetString() == id.ToString());
        Assert.Equal(HttpStatusCode.Conflict, (await AdminHelpers.Post(admin, $"/api/v1/admin/catalog-staging/{id}/approve", new { password = admin.Password })).StatusCode);
    }

    [Fact]
    public async Task Unknown_ids_are_not_found_and_a_row_taken_by_the_catalog_in_the_meantime_is_a_conflict()
    {
        var (admin, id, brand, name) = await QueuedAsync();
        Assert.Equal(HttpStatusCode.NotFound, (await AdminHelpers.Post(admin, $"/api/v1/admin/catalog-staging/{Guid.NewGuid()}/approve", new { password = admin.Password })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await AdminHelpers.Post(admin, $"/api/v1/admin/catalog-staging/{Guid.NewGuid()}/reject", new { password = admin.Password })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.Client.PostAsync("/api/v1/admin/catalog-staging/not-a-guid/approve", null)).StatusCode);

        await using (var scope = api.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CatalogDb>();
            var now = DateTimeOffset.UtcNow;
            db.Fragrances.Add(new Fragrance { Id = FragranceFactory.IdFor(brand, name), Name = name, House = brand, HouseSlug = TextNormalizer.Slugify(brand), CreatedAt = now, UpdatedAt = now });
            await db.SaveChangesAsync();
        }

        Assert.Equal(HttpStatusCode.Conflict, (await AdminHelpers.Post(admin, $"/api/v1/admin/catalog-staging/{id}/approve", new { password = admin.Password })).StatusCode);
    }
}
