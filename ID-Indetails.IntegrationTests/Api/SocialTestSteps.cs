using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Response.Auth;
using ID_Indetails.api.DTO.Response.Social;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Services.Social.Abstraction;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using SkiaSharp;

namespace ID_Indetails.IntegrationTests.Api;

/// <summary>What the social media tests do over and over: people, pictures in the library, and running the jobs by hand.</summary>
public sealed class SocialTestSteps(ApiFactory api, AuthTestSteps steps)
{
    private const string Assets = "/api/social/assets";

    private HttpClient Client => steps.Client;

    public static byte[] Jpeg(int width, int height)
    {
        using var bitmap = new SKBitmap(width, height);
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(new SKColor(205, 195, 180));
            using var wall = new SKPaint { Color = new SKColor(70, 95, 120) };
            canvas.DrawRect(width / 5f, height / 5f, width / 2f, height / 2f, wall);
        }

        using var jpeg = bitmap.PeekPixels().Encode(SKEncodedImageFormat.Jpeg, 90)!;
        return jpeg.ToArray();
    }

    public static (int Width, int Height, SKEncodedImageFormat Format) Read(byte[] picture)
    {
        using var codec = SKCodec.Create(new MemoryStream(picture))!;
        return (codec.Info.Width, codec.Info.Height, codec.EncodedFormat);
    }

    /// <summary>A super admin, who publishes, and one of social media's own staff, who drafts.</summary>
    public async Task<(AuthResponse SuperAdmin, AuthResponse Staff)> PeopleAsync()
    {
        var (_, _, superAdmin) = await steps.ActiveSuperAdminAsync();
        var (_, _, staff) = await steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Admin, DomainCodes.Social);
        return (superAdmin, staff);
    }

    /// <summary>Sends a picture to the library and prepares it, so it can go in a post.</summary>
    public async Task<SocialAssetResponse> PictureAsync(AuthResponse who, string fileName, int width = 3000, int height = 2000)
    {
        var added = await UploadAsync(who, fileName, Jpeg(width, height));
        await PrepareAllAsync();
        var ready = (await (await Client.GetAsync($"{Assets}/{added.Id}", who.AccessToken)).ReadAsync<SocialAssetDetailResponse>()).Asset;
        ready.Status.ShouldBe(SocialAssetStatus.Ready);
        return ready;
    }

    /// <summary>Sends a file to the library the way the browser does. It comes back as it arrived: still to be prepared.</summary>
    public async Task<SocialAssetResponse> UploadAsync(AuthResponse who, string fileName, byte[] bytes)
    {
        var started = await (await Client.PostJsonAsync(
            $"{Assets}/uploads", new { clientToken = Guid.NewGuid().ToString(), fileName, size = bytes.Length }, who.AccessToken))
            .ReadAsync<SocialUploadStartedResponse>();
        var links = await (await Client.PostJsonAsync($"{Assets}/uploads/{started.UploadId}/parts", new { partNumbers = new[] { 1 } }, who.AccessToken))
            .ReadAsync<SocialPartLinksResponse>();
        (await Client.PutAsync(links.Parts.Single().Url, new ByteArrayContent(bytes))).IsSuccessStatusCode.ShouldBeTrue();
        var completed = await Client.PostEmptyAsync($"{Assets}/uploads/{started.UploadId}/complete", who.AccessToken);
        ((int)completed.StatusCode).ShouldBe(200, await completed.Content.ReadAsStringAsync());
        return await completed.ReadAsync<SocialAssetResponse>();
    }

    /// <summary>What the library's worker does: prepares every waiting item.</summary>
    public async Task PrepareAllAsync()
    {
        await using var scope = api.Services.CreateAsyncScope();
        var processor = scope.ServiceProvider.GetRequiredService<ISocialMediaProcessor>();
        while (await processor.ProcessNextAsync())
        {
        }
    }

    /// <summary>What the publishing job does on each look. Returns how many places it handled.</summary>
    public async Task<int> PublishDueAsync()
    {
        await using var scope = api.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ISocialPublisher>().RunAsync();
    }

    public async Task<int> CleanUpAsync()
    {
        await using var scope = api.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ISocialMediaMaintenance>().CleanUpAsync();
    }
}
