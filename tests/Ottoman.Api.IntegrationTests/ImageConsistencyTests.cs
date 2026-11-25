using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Ottoman.Application.Images;
using Ottoman.Application.Shop;
using Ottoman.Infrastructure.Images;

namespace Ottoman.Api.IntegrationTests;

/// <summary>
/// The database and the image host cannot share a transaction, so these tests pin down what happens when one of
/// them fails: no picture is left in the store without a row pointing at it, and no row points at a deleted picture.
/// </summary>
[Collection("api")]
public class ImageConsistencyTests(ApiFixture api)
{
    private static int _seq;

    private OfflineImageStore Store => api.Services.GetRequiredService<OfflineImageStore>();

    private async Task<HttpClient> Admin() =>
        api.CreateClient().As(await api.CreateClient().LoginOk(ApiFixture.AdminEmail, ApiFixture.AdminPassword));

    private static MultipartFormDataContent Upload(byte[] bytes)
    {
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        return new MultipartFormDataContent { { file, "file", "a.png" } };
    }

    private static string Unique(string prefix) => $"{prefix} {Interlocked.Increment(ref _seq)} {Guid.NewGuid():N}";

    [Fact]
    public async Task Deleting_a_brand_removes_its_logo_from_the_image_store()
    {
        var admin = await Admin();
        var brand = (await (await admin.PostAsJsonAsync("/api/v1/brands", new NameRequest(Unique("Logo brend")))).Content.ReadFromJsonAsync<BrandDto>())!;

        var before = Store.Uploaded.Count;
        (await admin.PutAsync($"/api/v1/brands/{brand.Id}/logo", Upload(TestImages.Png(9100 + _seq)))).StatusCode.Should().Be(HttpStatusCode.OK);
        var key = Store.Uploaded.Skip(before).Single();

        (await admin.DeleteAsync($"/api/v1/brands/{brand.Id}")).StatusCode.Should().Be(HttpStatusCode.NoContent);

        Store.Deleted.Should().Contain(key, "the logo must not stay behind in the image store");
    }

    [Fact]
    public async Task A_brand_that_cannot_be_deleted_keeps_its_logo()
    {
        var admin = await Admin();
        var brand = (await (await admin.PostAsJsonAsync("/api/v1/brands", new NameRequest(Unique("Brend s proizvodom")))).Content.ReadFromJsonAsync<BrandDto>())!;
        var before = Store.Uploaded.Count;
        await admin.PutAsync($"/api/v1/brands/{brand.Id}/logo", Upload(TestImages.Png(9200 + _seq)));
        var key = Store.Uploaded.Skip(before).Single();
        (await admin.PostAsJsonAsync("/api/v1/products",
            new ProductUpsertRequest(Unique("Proizvod"), "opis", brand.Id, null, 10m, 5, null, true))).StatusCode.Should().Be(HttpStatusCode.Created);

        (await admin.DeleteAsync($"/api/v1/brands/{brand.Id}")).StatusCode.Should().Be(HttpStatusCode.Conflict);

        Store.Deleted.Should().NotContain(key, "the brand and its logo are still in use");
    }

    // ---- the Cloudinary client itself

    /// <summary>The first request (the upload) fails after the file was sent; the next one (the clean-up) is recorded.</summary>
    private sealed class LostAnswer(Exception failure) : HttpMessageHandler
    {
        public string? UploadedPublicId;
        public string? DestroyedPublicId;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var body = await request.Content!.ReadAsStringAsync(CancellationToken.None);
            if (request.RequestUri!.AbsolutePath.EndsWith("/image/upload", StringComparison.Ordinal))
            {
                UploadedPublicId = Field(body, "public_id");
                throw failure; // Cloudinary may or may not have stored it; the answer never arrived
            }
            DestroyedPublicId = Field(body, "public_id");
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"result\":\"ok\"}") };
        }

        private static string? Field(string body, string name)
        {
            // multipart: name="public_id" CRLF CRLF VALUE CRLF ...   urlencoded: public_id=VALUE&...
            // .NET writes the name quoted or not depending on its characters.
            var i = body.IndexOf($"name=\"{name}\"", StringComparison.Ordinal);
            if (i < 0) i = body.IndexOf($"name={name}\r\n", StringComparison.Ordinal);
            if (i >= 0)
            {
                var start = body.IndexOf("\r\n\r\n", i, StringComparison.Ordinal) + 4;
                return body[start..body.IndexOf("\r\n", start, StringComparison.Ordinal)];
            }
            var pair = body.Split('&').FirstOrDefault(p => p.StartsWith(name + "=", StringComparison.Ordinal));
            return pair is null ? null : Uri.UnescapeDataString(pair[(name.Length + 1)..]);
        }
    }

    private static CloudinaryImageStore Cloudinary(HttpMessageHandler handler) =>
        new(new HttpClient(handler) { BaseAddress = CloudinaryImageStore.BaseAddress },
            Options.Create(new ImageOptions { CloudName = "c", ApiKey = "k", ApiSecret = "s" }), TimeProvider.System);

    [Theory]
    [InlineData(typeof(TaskCanceledException))]
    [InlineData(typeof(HttpRequestException))]
    public async Task When_the_answer_to_an_upload_is_lost_the_file_is_deleted_by_the_id_we_chose(Type failure)
    {
        var handler = new LostAnswer((Exception)Activator.CreateInstance(failure)!);

        var thrown = await Record.ExceptionAsync(() => Cloudinary(handler).UploadAsync(new MemoryStream([1, 2, 3]), "ottoman/products", default));

        thrown.Should().BeOfType(failure, "the caller still sees the original failure");

        handler.UploadedPublicId.Should().StartWith("ottoman/products/");
        handler.DestroyedPublicId.Should().Be(handler.UploadedPublicId, "it may have been stored, so it is removed again");
    }

    // ---- a failing delete is retried

    private sealed class FlakyDelete(int failures) : IImageStore
    {
        public int DeleteCalls;
        public List<string> Deleted { get; } = [];

        public Task<string> UploadAsync(Stream content, string folder, CancellationToken ct) =>
            Task.FromResult($"{folder}/flaky-{Guid.NewGuid():N}");

        public Task DeleteAsync(string key, CancellationToken ct)
        {
            if (Interlocked.Increment(ref DeleteCalls) <= failures) throw new HttpRequestException("image host unavailable");
            lock (Deleted) Deleted.Add(key);
            return Task.CompletedTask;
        }
    }

    [Theory]
    [InlineData(2, true)]   // two hiccups, then it works: no orphan
    [InlineData(5, false)]  // a longer outage: logged, and the request itself still succeeds
    public async Task A_failing_delete_is_retried_and_never_fails_the_request(int failures, bool deleted)
    {
        var store = new FlakyDelete(failures);
        using var host = api.WithWebHostBuilder(b => b.ConfigureServices(s => s.AddSingleton<IImageStore>(store)));
        var admin = host.CreateClient().As(await host.CreateClient().LoginOk(ApiFixture.AdminEmail, ApiFixture.AdminPassword));

        var product = (await (await admin.PostAsJsonAsync("/api/v1/products",
            new ProductUpsertRequest(Unique("Retry"), "opis", null, null, 10m, 5, null, true))).Content.ReadFromJsonAsync<ProductDto>())!;
        var added = (await (await admin.PostAsync($"/api/v1/products/{product.Id}/images", Upload(TestImages.Png(9300 + failures)))).Content.ReadFromJsonAsync<ProductDto>())!;

        var removed = await admin.DeleteAsync($"/api/v1/products/{product.Id}/images/{added.Images.Single().Id}");

        removed.StatusCode.Should().Be(HttpStatusCode.OK);
        (store.Deleted.Count == 1).Should().Be(deleted);
        store.DeleteCalls.Should().BeLessThanOrEqualTo(3, "three attempts at most");
    }
}
