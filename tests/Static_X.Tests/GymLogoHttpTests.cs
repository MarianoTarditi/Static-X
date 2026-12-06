using System.Buffers.Binary;
using System.Data.Common;
using System.IO.Compression;
using DAL;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Entity;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Xunit;

namespace Static_X.Tests;

public sealed class GymLogoHttpTests
{
    private const string Route = "/api/gym/settings/profile/logo";
    private const string Admin = "logo-admin@example.invalid";
    private const string Password = "CorrectPassword1!";
    private static readonly byte[] Png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+ip1sAAAAASUVORK5CYII=");
    private static readonly byte[] Webp = Convert.FromBase64String("UklGRhoAAABXRUJQVlA4TA0AAAAvAAAAEAcQERGIiP4HAA==");
    // The same 1 × 1 VP8L frame in RIFF with VP8X, orientation EXIF, and XMP before VP8L.
    private static readonly byte[] WebpWithLeadingMetadata = Convert.FromBase64String(
        "UklGRvYAAABXRUJQVlA4WAoAAAAcAAAAAAAAAAAARVhJRiAAAABFeGlmAABJSSoACAAAAAEAEgEDAAEAAAABAAAAAAAAAFhNUCCaAAAAPHg6eG1wbWV0YSB4bWxuczp4PSJhZG9iZTpuczptZXRhLyI+PHJkZjpSREYgeG1sbnM6cmRmPSJodHRwOi8vd3d3LnczLm9yZy8xOTk5LzAyLzIyLXJkZi1zeW50YXgtbnMjIj48cmRmOkRlc2NyaXB0aW9uIHJkZjphYm91dD0iIi8+PC9yZGY6UkRGPjwveDp4bXBtZXRhPlZQOEwNAAAALwAAABAHEBERiIj+BwA=");

    [Fact]
    public async Task Logo_ValidatesRealFormats_AndSupportsPrivateLifecycle()
    {
        await using var app = await AccountHttpTests.TestApp.CreateAsync();
        var gym = await app.CreateGymAsync();
        await app.CreateAccountAsync(gym, Admin, Password, true, AccountRole.GymAdmin);
        using var client = app.Client();
        Assert.Equal(HttpStatusCode.OK, (await app.LoginAsync(client, null, Admin, Password)).StatusCode);
        await AssertErrorAsync(await client.GetAsync(Route), HttpStatusCode.NotFound, "El gimnasio no tiene un logo configurado.");

        foreach (var (bytes, mime) in new[]
        {
            (Png, "image/png"), (CreateJpeg(), "image/jpeg"), (CreateProgressiveJpeg(), "image/jpeg"),
            (Webp, "image/webp"), (WebpWithLeadingMetadata, "image/webp")
        })
        {
            await AssertEmptyAsync(await SendAsync(client, HttpMethod.Put, bytes), HttpStatusCode.NoContent);
            await AssertLogoAsync(client, bytes, mime);
        }

        await AssertEmptyAsync(await SendAsync(client, HttpMethod.Delete), HttpStatusCode.NoContent);
        await AssertErrorAsync(await client.GetAsync(Route), HttpStatusCode.NotFound, "El gimnasio no tiene un logo configurado.");
        await AssertEmptyAsync(await SendAsync(client, HttpMethod.Delete), HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Logo_RejectsMalformedAndOversizedInputAndPreservesPreviousBytes()
    {
        await using var app = await AccountHttpTests.TestApp.CreateAsync();
        var gym = await app.CreateGymAsync();
        await app.CreateAccountAsync(gym, Admin, Password, true, AccountRole.GymAdmin);
        using var client = app.Client();
        Assert.Equal(HttpStatusCode.OK, (await app.LoginAsync(client, null, Admin, Password)).StatusCode);
        await AssertEmptyAsync(await SendAsync(client, HttpMethod.Put, Png), HttpStatusCode.NoContent);

        var badCrc = Png.ToArray();
        badCrc[^1] ^= 1;
        foreach (var bytes in new[]
        {
            Array.Empty<byte>(), "<svg/>"u8.ToArray(), Png[..^1], badCrc, [.. Png, 0],
            CreateJpeg()[..^2], Webp[..^1], CreateJpeg(1025), CreateJpeg(height: 1025),
            CreateSizedPng(1025, 1), CreateSizedPng(1, 1025), WebpWithWidth(1025)
        })
        {
            await AssertErrorAsync(await SendAsync(client, HttpMethod.Put, bytes), HttpStatusCode.BadRequest,
                "El logo debe ser una imagen PNG, JPEG o WebP válida de hasta 1024 × 1024 píxeles.");
            await AssertLogoAsync(client, Png, "image/png");
        }
        foreach (var stream in new[] { false, true })
        {
            await AssertErrorAsync(await SendAsync(client, HttpMethod.Put, new byte[1048577], stream: stream),
                HttpStatusCode.RequestEntityTooLarge, "El logo no puede superar 1 MiB.");
            await AssertLogoAsync(client, Png, "image/png");
        }
    }

    [Theory]
    [InlineData(1, 0)]
    [InlineData(0, 0x10)]
    [InlineData(0, 0x01)]
    public async Task Logo_RejectsUndefinedJpegTableReferencesAndPreservesPreviousBytes(byte quantization, byte selectors)
    {
        await using var app = await AccountHttpTests.TestApp.CreateAsync();
        var gym = await app.CreateGymAsync();
        await app.CreateAccountAsync(gym, Admin, Password, true, AccountRole.GymAdmin);
        using var client = app.Client();
        Assert.Equal(HttpStatusCode.OK, (await app.LoginAsync(client, null, Admin, Password)).StatusCode);
        var jpeg = CreateJpeg();
        await AssertEmptyAsync(await SendAsync(client, HttpMethod.Put, jpeg), HttpStatusCode.NoContent);

        await AssertErrorAsync(await SendAsync(client, HttpMethod.Put, CreateJpeg(quantization: quantization, selectors: selectors)),
            HttpStatusCode.BadRequest, "El logo debe ser una imagen PNG, JPEG o WebP válida de hasta 1024 × 1024 píxeles.");
        await AssertLogoAsync(client, jpeg, "image/jpeg");
    }

    [Theory]
    [InlineData("anonymous", HttpStatusCode.Unauthorized)]
    [InlineData("platform", HttpStatusCode.Forbidden)]
    [InlineData("trainer", HttpStatusCode.Forbidden)]
    [InlineData("student", HttpStatusCode.Forbidden)]
    public async Task Logo_RequiresSelectedAdministratorAndCsrf(string scenario, HttpStatusCode status)
    {
        await using var app = await AccountHttpTests.TestApp.CreateAsync();
        var gym = await app.CreateGymAsync();
        await app.CreateAccountAsync(gym, Admin, Password, true, AccountRole.GymAdmin);
        using var admin = app.Client();
        Assert.Equal(HttpStatusCode.OK, (await app.LoginAsync(admin, null, Admin, Password)).StatusCode);
        await AssertEmptyAsync(await SendAsync(admin, HttpMethod.Put, Png), HttpStatusCode.NoContent);
        const string other = "logo-other@example.invalid";
        using var client = app.Client();
        if (scenario == "platform") await app.CreateGlobalAsync(other, Password);
        if (scenario is "trainer" or "student")
            await app.CreateAccountAsync(gym, other, Password, true, scenario == "trainer" ? AccountRole.Trainer : AccountRole.Student);
        if (scenario != "anonymous") Assert.Equal(HttpStatusCode.OK, (await app.LoginAsync(client, null, other, Password)).StatusCode);

        await AssertEmptyAsync(await client.GetAsync(Route), status);
        await AssertEmptyAsync(await SendAsync(client, HttpMethod.Put, Webp, csrf: false), status);
        await AssertEmptyAsync(await SendAsync(client, HttpMethod.Delete, csrf: false), status);
        await AssertErrorAsync(await SendAsync(admin, HttpMethod.Put, Webp, csrf: false), HttpStatusCode.BadRequest, "La solicitud no es válida.");
        await AssertErrorAsync(await SendAsync(admin, HttpMethod.Delete, csrf: false), HttpStatusCode.BadRequest, "La solicitud no es válida.");
        await AssertLogoAsync(admin, Png, "image/png");
    }

    [Fact]
    public async Task Logo_IsolatesGymsAndRollsBackWhenStorageCommitFails()
    {
        var fault = new FailCommit();
        await using var app = await AccountHttpTests.TestApp.CreateAsync(tenantCommitInterceptor: fault);
        var gym = await app.CreateGymAsync();
        var otherGym = await app.CreateGymAsync();
        var person = await app.CreateAccountAsync(gym, Admin, Password, true, AccountRole.GymAdmin);
        using (var scope = app.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
            db.GymMemberships.Add(new GymMembership { AccountId = person.Id, GymId = otherGym, Role = AccountRole.GymAdmin, IsAccepted = true, IsEnabled = true });
            await db.SaveChangesAsync();
        }
        using var client = app.Client();
        using var second = app.Client();
        Assert.Equal(HttpStatusCode.OK, (await app.LoginAsync(client, null, Admin, Password)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await app.LoginAsync(second, null, Admin, Password)).StatusCode);
        await AssertEmptyAsync(await client.GetAsync(Route), HttpStatusCode.Forbidden);
        await AssertEmptyAsync(await SendAsync(client, HttpMethod.Put, Png), HttpStatusCode.Forbidden);
        await AssertEmptyAsync(await SendAsync(client, HttpMethod.Delete), HttpStatusCode.Forbidden);
        Assert.Equal(HttpStatusCode.OK, (await app.PostAsync(client, "/api/account/memberships/select", new { gymId = gym })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await app.PostAsync(second, "/api/account/memberships/select", new { gymId = otherGym })).StatusCode);
        await AssertEmptyAsync(await SendAsync(client, HttpMethod.Put, Png), HttpStatusCode.NoContent);
        await AssertErrorAsync(await second.GetAsync(Route), HttpStatusCode.NotFound, "El gimnasio no tiene un logo configurado.");
        await AssertEmptyAsync(await SendAsync(second, HttpMethod.Put, Webp), HttpStatusCode.NoContent);
        foreach (var method in new[] { HttpMethod.Put, HttpMethod.Delete })
        {
            fault.Armed = true;
            await AssertErrorAsync(await SendAsync(client, method, method == HttpMethod.Put ? CreateJpeg() : null),
                HttpStatusCode.InternalServerError, "No se pudo procesar el logo del gimnasio.");
            Assert.False(fault.Armed);
            await AssertLogoAsync(client, Png, "image/png");
            await AssertLogoAsync(second, Webp, "image/webp");
        }
    }

    [Fact]
    public async Task Logo_AcceptsExactByteAndDimensionLimits()
    {
        await using var app = await AccountHttpTests.TestApp.CreateAsync();
        var gym = await app.CreateGymAsync();
        await app.CreateAccountAsync(gym, Admin, Password, true, AccountRole.GymAdmin);
        using var client = app.Client();
        Assert.Equal(HttpStatusCode.OK, (await app.LoginAsync(client, null, Admin, Password)).StatusCode);
        var exact = CreateSizedPng(1024, 1024, exactLength: 1048576);
        Assert.Equal(1048576, exact.Length);
        await AssertEmptyAsync(await SendAsync(client, HttpMethod.Put, exact, stream: true), HttpStatusCode.NoContent);
        await AssertLogoAsync(client, exact, "image/png");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Logo_DeniesStaleOrDisabledSelectedSession(bool disableGym)
    {
        await using var app = await AccountHttpTests.TestApp.CreateAsync();
        var gym = await app.CreateGymAsync();
        var person = await app.CreateAccountAsync(gym, Admin, Password, true, AccountRole.GymAdmin);
        using var client = app.Client();
        Assert.Equal(HttpStatusCode.OK, (await app.LoginAsync(client, null, Admin, Password)).StatusCode);
        await AssertEmptyAsync(await SendAsync(client, HttpMethod.Put, Png), HttpStatusCode.NoContent);
        using (var scope = app.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
            if (disableGym) (await db.Gimnasios.SingleAsync(value => value.Id == gym)).IsEnabled = false;
            else (await db.GymMemberships.SingleAsync(value => value.AccountId == person.Id && value.GymId == gym)).Revision = Guid.NewGuid();
            await db.SaveChangesAsync();
        }

        await AssertEmptyAsync(await client.GetAsync(Route), HttpStatusCode.Unauthorized);
        await AssertEmptyAsync(await SendAsync(client, HttpMethod.Put, Webp, csrf: false), HttpStatusCode.Unauthorized);
        await AssertEmptyAsync(await SendAsync(client, HttpMethod.Delete, csrf: false), HttpStatusCode.Unauthorized);
        if (disableGym)
        {
            using var scope = app.Factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<StaticXDbContext>();
            (await db.Gimnasios.SingleAsync(value => value.Id == gym)).IsEnabled = true;
            await db.SaveChangesAsync();
        }
        Assert.Equal(HttpStatusCode.OK, (await app.LoginAsync(client, null, Admin, Password)).StatusCode);
        await AssertLogoAsync(client, Png, "image/png");
    }

    [Fact]
    public async Task Logo_RechecksSelectedMembershipAfterWriteTransactionStarts()
    {
        var revoke = new RevokeAtWriteStart();
        await using var app = await AccountHttpTests.TestApp.CreateAsync(tenantCommitInterceptor: revoke);
        var gym = await app.CreateGymAsync();
        await app.CreateAccountAsync(gym, Admin, Password, true, AccountRole.GymAdmin);
        using var client = app.Client();
        Assert.Equal(HttpStatusCode.OK, (await app.LoginAsync(client, null, Admin, Password)).StatusCode);
        await AssertEmptyAsync(await SendAsync(client, HttpMethod.Put, Png), HttpStatusCode.NoContent);
        foreach (var method in new[] { HttpMethod.Put, HttpMethod.Delete })
        {
            revoke.Armed = true;
            await AssertEmptyAsync(await SendAsync(client, method, method == HttpMethod.Put ? Webp : null), HttpStatusCode.Forbidden);
            Assert.Equal(1, revoke.Affected);
            await AssertLogoAsync(client, Png, "image/png");
        }
    }

    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, HttpMethod method, byte[]? bytes = null,
        bool csrf = true, bool stream = false)
    {
        using var message = new HttpRequestMessage(method, Route);
        if (bytes is not null)
        {
            message.Content = stream ? new UnknownLengthBody(bytes) : new ByteArrayContent(bytes);
            message.Content.Headers.ContentType = new("image/svg+xml");
        }
        if (csrf)
        {
            var token = await client.GetFromJsonAsync<JsonElement>("/api/account/csrf");
            message.Headers.Add("X-CSRF-TOKEN", token.GetProperty("token").GetString());
        }
        return await client.SendAsync(message);
    }

    private static async Task AssertLogoAsync(HttpClient client, byte[] bytes, string mime)
    {
        using var response = await client.GetAsync(Route);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        AssertPrivate(response);
        Assert.Equal(mime, response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(bytes, await response.Content.ReadAsByteArrayAsync());
    }

    private static async Task AssertEmptyAsync(HttpResponseMessage response, HttpStatusCode status)
    {
        using (response)
        {
            Assert.Equal(status, response.StatusCode);
            AssertPrivate(response);
            Assert.Empty(await response.Content.ReadAsByteArrayAsync());
        }
    }

    private static async Task AssertErrorAsync(HttpResponseMessage response, HttpStatusCode status, string title)
    {
        using (response)
        {
            Assert.Equal(status, response.StatusCode);
            AssertPrivate(response);
            Assert.Equal(title, (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("title").GetString());
        }
    }

    private static void AssertPrivate(HttpResponseMessage response)
    {
        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
    }

    // Baseline grayscale JPEG: a minimal quantization table and two one-symbol Huffman tables.
    private static byte[] CreateJpeg(int width = 1, int height = 1, byte quantization = 0, byte selectors = 0) =>
    [
        0xff, 0xd8, 0xff, 0xdb, 0, 67, 0, .. Enumerable.Repeat((byte)1, 64),
        0xff, 0xc0, 0, 11, 8, (byte)(height >> 8), (byte)height, (byte)(width >> 8), (byte)width, 1, 1, 0x11, quantization,
        0xff, 0xc4, 0, 38, 0, 1, .. new byte[16], 0x10, 1, .. new byte[16],
        0xff, 0xda, 0, 8, 1, 1, selectors, 0, 63, 0, 0x3f, 0xff, 0xd9
    ];

    // Grayscale progressive JPEG: separate DC first, DC refinement, and AC first scans with Huffman ID 1 only.
    private static byte[] CreateProgressiveJpeg() =>
    [
        0xff, 0xd8, 0xff, 0xc2, 0, 11, 8, 0, 1, 0, 1, 1, 1, 0x11, 0,
        0xff, 0xdb, 0, 67, 0, .. Enumerable.Repeat((byte)1, 64),
        0xff, 0xc4, 0, 20, 0x01, 1, .. new byte[16],
        0xff, 0xda, 0, 8, 1, 1, 0x10, 0, 0, 1, 0x7f,
        0xff, 0xda, 0, 8, 1, 1, 0, 0, 0, 0x10, 0x7f,
        0xff, 0xc4, 0, 20, 0x11, 1, .. new byte[16],
        0xff, 0xda, 0, 8, 1, 1, 1, 1, 63, 0, 0x7f, 0xff, 0xd9
    ];

    private static byte[] WebpWithWidth(int width)
    {
        var image = Webp.ToArray();
        var header = BinaryPrimitives.ReadUInt32LittleEndian(image.AsSpan(21));
        BinaryPrimitives.WriteUInt32LittleEndian(image.AsSpan(21), (header & ~0x3fffu) | (uint)(width - 1));
        return image;
    }

    private static byte[] CreateSizedPng(int width, int height, int? exactLength = null)
    {
        using var output = new MemoryStream();
        output.Write(Png.AsSpan(0, 8));
        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), height);
        header[8] = 8;
        WritePngChunk(output, "IHDR"u8, header);
        using var compressed = new MemoryStream();
        using (var zlib = new ZLibStream(compressed, CompressionLevel.Fastest, leaveOpen: true))
        {
            var row = new byte[width + 1];
            for (var i = 0; i < height; i++) zlib.Write(row);
        }
        WritePngChunk(output, "IDAT"u8, compressed.ToArray());
        if (exactLength is int length)
        {
            var comment = new byte[length - (int)output.Length - 24];
            Array.Fill(comment, (byte)'a');
            "Comment\0"u8.CopyTo(comment);
            WritePngChunk(output, "tEXt"u8, comment);
        }
        output.Write(Png.AsSpan(Png.Length - 12));
        return output.ToArray();
    }

    private static void WritePngChunk(Stream output, ReadOnlySpan<byte> type, ReadOnlySpan<byte> data)
    {
        Span<byte> field = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(field, data.Length);
        output.Write(field);
        output.Write(type);
        output.Write(data);
        var crc = uint.MaxValue;
        foreach (var value in new[] { type.ToArray(), data.ToArray() }.SelectMany(bytes => bytes))
        {
            crc ^= value;
            for (var bit = 0; bit < 8; bit++) crc = (crc >> 1) ^ ((crc & 1) != 0 ? 0xedb88320u : 0);
        }
        BinaryPrimitives.WriteUInt32BigEndian(field, ~crc);
        output.Write(field);
    }

    private sealed class RevokeAtWriteStart : DbTransactionInterceptor
    {
        public bool Armed { get; set; }
        public int Affected { get; private set; }

        public override async ValueTask<DbTransaction> TransactionStartedAsync(DbConnection connection, TransactionEndEventData eventData,
            DbTransaction result, CancellationToken cancellationToken = default)
        {
            if (!Armed) return result;
            Armed = false;
            await using var command = connection.CreateCommand();
            command.Transaction = result;
            command.CommandText = "UPDATE GymMemberships SET Revision = @revision";
            var revision = command.CreateParameter();
            revision.ParameterName = "@revision";
            revision.Value = Guid.NewGuid();
            command.Parameters.Add(revision);
            Affected = await command.ExecuteNonQueryAsync(cancellationToken);
            return result;
        }
    }

    private sealed class UnknownLengthBody : ByteArrayContent
    {
        public UnknownLengthBody(byte[] bytes) : base(bytes) { }
        protected override bool TryComputeLength(out long length) { length = 0; return false; }
    }

    private sealed class FailCommit : DbTransactionInterceptor
    {
        public bool Armed { get; set; }

        public override ValueTask<InterceptionResult> TransactionCommittingAsync(DbTransaction transaction,
            TransactionEventData eventData, InterceptionResult result, CancellationToken cancellationToken = default)
        {
            if (!Armed) return ValueTask.FromResult(result);
            Armed = false;
            throw new InvalidOperationException("Simulated storage failure.");
        }
    }
}
