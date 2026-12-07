using ID_Indetails.api.Business.Social;
using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Response.Auth;
using ID_Indetails.api.DTO.Response.Social;
using ID_Indetails.api.DTO.Response.Website;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Services.Social.Abstraction;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using SkiaSharp;

namespace ID_Indetails.IntegrationTests.Api;

/// <summary>
/// The social media library (docs/social-media.md, "The library"), against the local content store. The worker and the
/// clean-up are off in tests, so each test runs them by hand once its data is ready.
/// </summary>
public class SocialAssetsTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private const string Assets = "/api/social/assets";
    private const string Settings = "/api/social/settings";

    private readonly AuthTestSteps _steps = new(api);
    private HttpClient Client => _steps.Client;

    private static byte[] Jpeg(int width, int height)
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

    private static (int Width, int Height, SKEncodedImageFormat Format) Read(byte[] picture)
    {
        using var codec = SKCodec.Create(new MemoryStream(picture))!;
        return (codec.Info.Width, codec.Info.Height, codec.EncodedFormat);
    }

    private async Task<(AuthResponse SuperAdmin, AuthResponse Staff)> PeopleAsync()
    {
        var (_, _, superAdmin) = await _steps.ActiveSuperAdminAsync();
        var (_, _, staff) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Admin, DomainCodes.Social);
        return (superAdmin, staff);
    }

    private async Task KeepOriginalsAsync(AuthResponse superAdmin, bool keep)
    {
        var saved = await Client.PutJsonAsync(Settings, new { keepOriginals = keep, retentionDays = 90 }, superAdmin.AccessToken);
        saved.IsSuccessStatusCode.ShouldBeTrue(await saved.Content.ReadAsStringAsync());
    }

    private Task<HttpResponseMessage> StartAsync(AuthResponse who, string fileName, long size, string? token = null)
        => Client.PostJsonAsync($"{Assets}/uploads", new { clientToken = token ?? Guid.NewGuid().ToString(), fileName, size }, who.AccessToken);

    private async Task<SocialUploadStartedResponse> StartedAsync(AuthResponse who, string fileName, long size, string? token = null)
    {
        var response = await StartAsync(who, fileName, size, token);
        ((int)response.StatusCode).ShouldBe(201, await response.Content.ReadAsStringAsync());
        return await response.ReadAsync<SocialUploadStartedResponse>();
    }

    /// <summary>Sends the file's only part as the browser does: the raw bytes to the signed link, with no token.</summary>
    private async Task SendAsync(AuthResponse who, long uploadId, byte[] bytes)
    {
        var links = await (await Client.PostJsonAsync($"{Assets}/uploads/{uploadId}/parts", new { partNumbers = new[] { 1 } }, who.AccessToken))
            .ReadAsync<SocialPartLinksResponse>();
        var sent = await Client.PutAsync(links.Parts.Single().Url, new ByteArrayContent(bytes));
        sent.IsSuccessStatusCode.ShouldBeTrue(await sent.Content.ReadAsStringAsync());
    }

    private Task<HttpResponseMessage> CompleteAsync(AuthResponse who, long uploadId)
        => Client.PostEmptyAsync($"{Assets}/uploads/{uploadId}/complete", who.AccessToken);

    /// <summary>Sends a whole picture and completes it: the item still waits to be prepared.</summary>
    private async Task<SocialAssetResponse> UploadAsync(AuthResponse who, string fileName, byte[] bytes)
    {
        var started = await StartedAsync(who, fileName, bytes.Length);
        started.PartCount.ShouldBe(1);
        await SendAsync(who, started.UploadId, bytes);
        var completed = await CompleteAsync(who, started.UploadId);
        ((int)completed.StatusCode).ShouldBe(200, await completed.Content.ReadAsStringAsync());
        return await completed.ReadAsync<SocialAssetResponse>();
    }

    /// <summary>What the worker does: prepares every waiting item, oldest first.</summary>
    private async Task PrepareAllAsync()
    {
        await using var scope = api.Services.CreateAsyncScope();
        var processor = scope.ServiceProvider.GetRequiredService<ISocialMediaProcessor>();
        while (await processor.ProcessNextAsync())
        {
        }
    }

    private async Task<int> CleanUpAsync()
    {
        await using var scope = api.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ISocialMediaMaintenance>().CleanUpAsync();
    }

    private async Task<SocialAssetDetailResponse> DetailAsync(AuthResponse who, long id)
    {
        var response = await Client.GetAsync($"{Assets}/{id}", who.AccessToken);
        ((int)response.StatusCode).ShouldBe(200, await response.Content.ReadAsStringAsync());
        return await response.ReadAsync<SocialAssetDetailResponse>();
    }

    private async Task<SocialAssetsResponse> ListAsync(AuthResponse who, string query = "")
    {
        var response = await Client.GetAsync($"{Assets}{query}", who.AccessToken);
        ((int)response.StatusCode).ShouldBe(200, await response.Content.ReadAsStringAsync());
        return await response.ReadAsync<SocialAssetsResponse>();
    }

    [Fact]
    public async Task A_picture_is_sent_prepared_and_listed_with_its_copies()
    {
        var (superAdmin, staff) = await PeopleAsync();
        await KeepOriginalsAsync(superAdmin, keep: true);
        var photo = Jpeg(6000, 4000);

        var added = await UploadAsync(staff, "Villa Rizk - pool.jpg", photo);
        added.Status.ShouldBe(SocialAssetStatus.Processing);
        added.Name.ShouldBe("Villa Rizk - pool");
        added.Source.ShouldBe(SocialAssetSource.Upload);
        added.ThumbnailUrl.ShouldBeNull();
        added.UploadedBy!.Id.ShouldBe(staff.User.Id);

        await PrepareAllAsync();

        var detail = await DetailAsync(staff, added.Id);
        var item = detail.Asset;
        item.Status.ShouldBe(SocialAssetStatus.Ready);
        (item.Width, item.Height).ShouldBe((6000, 4000));
        item.OriginalBytes.ShouldBe(photo.Length);
        item.HasOriginal.ShouldBeTrue();
        item.StoredBytes.ShouldBeGreaterThan(photo.Length);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        item.DeletesOn!.Value.ShouldBeInRange(today.AddDays(90), today.AddDays(91));

        // the working copy is what gets edited and posted: a JPEG of at most 4096 pixels
        detail.WorkingContentType.ShouldBe("image/jpeg");
        Read(await Client.GetByteArrayAsync(detail.WorkingUrl)).ShouldBe((4096, 2731, SKEncodedImageFormat.Jpeg));
        Read(await Client.GetByteArrayAsync(item.ThumbnailUrl)).ShouldBe((480, 320, SKEncodedImageFormat.Webp));

        var original = await (await Client.GetAsync($"{Assets}/{added.Id}/link?original=true", staff.AccessToken)).ReadAsync<SocialAssetLinkResponse>();
        (await Client.GetByteArrayAsync(original.Url)).ShouldBe(photo);

        var listed = await ListAsync(staff, "?search=rizk");
        listed.Items.ShouldContain(i => i.Id == added.Id);
        listed.StorageReady.ShouldBeTrue();
        listed.CanManage.ShouldBeTrue();
        listed.RetentionDays.ShouldBe(90);
        listed.AcceptedExtensions.ShouldBe([.. SocialMediaRules.PhotoExtensions, .. SocialMediaRules.VideoExtensions]);
        (listed.MaxBytes, listed.MaxVideoBytes).ShouldBe((SocialMediaRules.MaxPhotoBytes, 1024L * 1024 * 1024));
        listed.Usage.Items.ShouldBeGreaterThan(0);
        listed.Usage.Bytes.ShouldBeGreaterThanOrEqualTo(item.StoredBytes);
        (await ListAsync(staff, "?search=nothing-like-this")).Items.ShouldBeEmpty();
    }

    [Fact]
    public async Task With_originals_off_only_the_working_copy_is_kept()
    {
        var (superAdmin, staff) = await PeopleAsync();
        await KeepOriginalsAsync(superAdmin, keep: false);
        try
        {
            var added = await UploadAsync(staff, "facade.jpg", Jpeg(1200, 800));
            await PrepareAllAsync();

            var item = (await DetailAsync(staff, added.Id)).Asset;
            item.Status.ShouldBe(SocialAssetStatus.Ready);
            item.HasOriginal.ShouldBeFalse();
            await (await Client.GetAsync($"{Assets}/{added.Id}/link?original=true", staff.AccessToken))
                .ShouldFailWithAsync(422, ErrorCodes.SocialAssetNotReady);
            (await Client.GetAsync($"{Assets}/{added.Id}/link", staff.AccessToken)).IsSuccessStatusCode.ShouldBeTrue();
        }
        finally
        {
            await KeepOriginalsAsync(superAdmin, keep: true);
        }
    }

    [Fact]
    public async Task Only_pictures_are_taken_and_what_arrives_must_be_what_was_announced()
    {
        var (_, staff) = await PeopleAsync();

        foreach (var name in new[] { "walkthrough.webm", "photo.heic", "deck.pdf" })
        {
            var refused = await (await StartAsync(staff, name, 5_000)).ShouldFailWithAsync(400, ErrorCodes.SocialFileTypeNotAllowed);
            refused.Errors!.Keys.ShouldBe(["fileName"]);
        }

        await (await StartAsync(staff, "huge.jpg", SocialMediaRules.MaxPhotoBytes + 1)).ShouldFailWithAsync(400, ErrorCodes.SocialFileTooLarge);
        await (await StartAsync(staff, "empty.jpg", 0)).ShouldFailWithAsync(400, ErrorCodes.ValidationFailed);

        // a PDF named like a picture
        byte[] pdf = [.. "%PDF-1.7\n"u8.ToArray(), .. new byte[100]];
        var disguised = await StartedAsync(staff, "plan.jpg", pdf.Length);
        await SendAsync(staff, disguised.UploadId, pdf);
        await (await CompleteAsync(staff, disguised.UploadId)).ShouldFailWithAsync(400, ErrorCodes.SocialFileContentMismatch);
        await (await CompleteAsync(staff, disguised.UploadId)).ShouldFailWithAsync(409, ErrorCodes.SocialUploadEnded);

        // fewer bytes than announced
        var photo = Jpeg(300, 200);
        var shortOne = await StartedAsync(staff, "short.jpg", photo.Length + 500);
        await SendAsync(staff, shortOne.UploadId, photo);
        await (await CompleteAsync(staff, shortOne.UploadId)).ShouldFailWithAsync(409, ErrorCodes.SocialUploadIncomplete);
    }

    [Fact]
    public async Task A_picture_that_cannot_be_read_fails_with_a_note_and_keeps_nothing()
    {
        var (_, staff) = await PeopleAsync();
        byte[] broken = [0xFF, 0xD8, 0xFF, 0xE0, .. new byte[300]];

        var added = await UploadAsync(staff, "broken.jpg", broken);
        await PrepareAllAsync();

        var item = (await DetailAsync(staff, added.Id)).Asset;
        item.Status.ShouldBe(SocialAssetStatus.Failed);
        item.FailureNote.ShouldBe(SocialMediaRules.UnreadableNote);
        item.StoredBytes.ShouldBe(0);
        item.HasOriginal.ShouldBeFalse();
        item.ThumbnailUrl.ShouldBeNull();
    }

    [Fact]
    public async Task Starting_a_file_twice_is_one_upload_and_only_its_owner_carries_it_on()
    {
        var (superAdmin, staff) = await PeopleAsync();
        var photo = Jpeg(300, 200);
        var token = Guid.NewGuid().ToString();

        var first = await StartedAsync(staff, "twice.jpg", photo.Length, token);
        (await StartedAsync(staff, "twice.jpg", photo.Length, token)).UploadId.ShouldBe(first.UploadId);

        // someone else can't send, complete or cancel it
        await (await Client.PostJsonAsync($"{Assets}/uploads/{first.UploadId}/parts", new { partNumbers = new[] { 1 } }, superAdmin.AccessToken))
            .ShouldFailWithAsync(404, ErrorCodes.NotFound);
        await (await CompleteAsync(superAdmin, first.UploadId)).ShouldFailWithAsync(404, ErrorCodes.NotFound);

        await SendAsync(staff, first.UploadId, photo);
        var done = await (await CompleteAsync(staff, first.UploadId)).ReadAsync<SocialAssetResponse>();
        // completing again answers the same item
        (await (await CompleteAsync(staff, first.UploadId)).ReadAsync<SocialAssetResponse>()).Id.ShouldBe(done.Id);

        var cancelled = await StartedAsync(staff, "cancelled.jpg", photo.Length);
        ((int)(await Client.DeleteAsync($"{Assets}/uploads/{cancelled.UploadId}", staff.AccessToken)).StatusCode).ShouldBe(204);
        await (await CompleteAsync(staff, cancelled.UploadId)).ShouldFailWithAsync(409, ErrorCodes.SocialUploadEnded);
    }

    [Fact]
    public async Task Viewers_look_managers_change_and_everyone_else_is_refused()
    {
        var (superAdmin, staff) = await PeopleAsync();
        var (_, _, designAdmin) = await _steps.InviteAndAcceptAsync(superAdmin, RoleCodes.Admin, DomainCodes.Design);
        var added = await UploadAsync(staff, "lobby.jpg", Jpeg(300, 200));
        await PrepareAllAsync();

        await (await Client.GetAsync(Assets)).ShouldFailWithAsync(401, ErrorCodes.Unauthenticated);
        await (await Client.GetAsync(Assets, designAdmin.AccessToken)).ShouldFailWithAsync(403, ErrorCodes.Forbidden);
        await (await Client.GetAsync($"{Assets}/{added.Id}", designAdmin.AccessToken)).ShouldFailWithAsync(403, ErrorCodes.Forbidden);
        await (await StartAsync(designAdmin, "mine.jpg", 100)).ShouldFailWithAsync(403, ErrorCodes.Forbidden);

        var grant = await Client.PutJsonAsync(
            $"/api/users/{designAdmin.User.Id}/permissions",
            new { changes = new[] { new { code = PermissionCodes.SocialView, action = "grant", reason = "Integration test" } } },
            superAdmin.AccessToken);
        grant.IsSuccessStatusCode.ShouldBeTrue(await grant.Content.ReadAsStringAsync());

        var seen = await ListAsync(designAdmin);
        seen.CanManage.ShouldBeFalse();
        seen.Items.ShouldContain(i => i.Id == added.Id);
        (await Client.GetAsync($"{Assets}/{added.Id}/link", designAdmin.AccessToken)).IsSuccessStatusCode.ShouldBeTrue();
        await (await StartAsync(designAdmin, "mine.jpg", 100)).ShouldFailWithAsync(403, ErrorCodes.Forbidden);
        await (await Client.PutJsonAsync($"{Assets}/{added.Id}", new { name = "Renamed" }, designAdmin.AccessToken)).ShouldFailWithAsync(403, ErrorCodes.Forbidden);
        await (await Client.DeleteAsync($"{Assets}/{added.Id}", designAdmin.AccessToken)).ShouldFailWithAsync(403, ErrorCodes.Forbidden);
        await (await Client.GetAsync($"{Assets}/website-pictures", designAdmin.AccessToken)).ShouldFailWithAsync(403, ErrorCodes.Forbidden);
    }

    [Fact]
    public async Task An_item_is_renamed_noted_and_removed_with_its_files()
    {
        var (_, staff) = await PeopleAsync();
        var added = await UploadAsync(staff, "stairs.jpg", Jpeg(300, 200));
        await PrepareAllAsync();
        var thumbnail = (await DetailAsync(staff, added.Id)).Asset.ThumbnailUrl!;
        (await Client.GetAsync(thumbnail)).IsSuccessStatusCode.ShouldBeTrue();

        var changed = await (await Client.PutJsonAsync(
            $"{Assets}/{added.Id}", new { name = "  The stair hall  ", note = "Shot at dusk", credit = "Photo: Karim Sakr" }, staff.AccessToken))
            .ReadAsync<SocialAssetResponse>();
        (changed.Name, changed.Note, changed.Credit).ShouldBe(("The stair hall", "Shot at dusk", "Photo: Karim Sakr"));

        var cleared = await (await Client.PutJsonAsync($"{Assets}/{added.Id}", new { name = "The stair hall", note = " " }, staff.AccessToken))
            .ReadAsync<SocialAssetResponse>();
        (cleared.Note, cleared.Credit).ShouldBe((null, null));

        var refused = await (await Client.PutJsonAsync($"{Assets}/{added.Id}", new { name = " ", note = new string('n', 501) }, staff.AccessToken))
            .ShouldFailWithAsync(400, ErrorCodes.ValidationFailed);
        refused.Errors!.Keys.ShouldBe(["name", "note"], ignoreOrder: true);

        ((int)(await Client.DeleteAsync($"{Assets}/{added.Id}", staff.AccessToken)).StatusCode).ShouldBe(204);
        await (await Client.GetAsync($"{Assets}/{added.Id}", staff.AccessToken)).ShouldFailWithAsync(404, ErrorCodes.NotFound);
        (await ListAsync(staff)).Items.ShouldNotContain(i => i.Id == added.Id);
        ((int)(await Client.GetAsync(thumbnail)).StatusCode).ShouldBe(404);
    }

    [Fact]
    public async Task Pictures_of_published_website_projects_are_brought_in_once()
    {
        var (superAdmin, staff) = await PeopleAsync();
        async Task<long> PictureAsync() => (await FileTests.UploadAsync(Client, FileTests.PhotoOf(640, 480), "villa.png", superAdmin.AccessToken)
            .ContinueWith(async t => await (await t).ReadAsync<ID_Indetails.api.DTO.Response.Files.FileResponse>()).Unwrap()).Id;
        async Task<WebsiteProjectResponse> ProjectAsync(string title, bool published, long card, long page)
        {
            var response = await Client.PostJsonAsync("/api/website/projects", new
            {
                title, type = "villa", status = "completed", year = 2022, city = "Beirut", country = "Lebanon",
                latitude = 33.893800m, longitude = 35.501800m, description = "A family villa above the sea.",
                thumbnailFileId = card, heroFileId = page, heroAlt = "The villa at dusk", published,
            }, superAdmin.AccessToken);
            ((int)response.StatusCode).ShouldBe(201, await response.Content.ReadAsStringAsync());
            return await response.ReadAsync<WebsiteProjectResponse>();
        }

        var (card, page, draftCard, draftPage) = (await PictureAsync(), await PictureAsync(), await PictureAsync(), await PictureAsync());
        var title = $"Villa {Guid.NewGuid():N}"[..14];
        var shown = await ProjectAsync(title, published: true, card, page);
        var hidden = await ProjectAsync($"Draft {Guid.NewGuid():N}"[..14], published: false, draftCard, draftPage);

        // a campaign about a published website project shows its card picture; a draft project's isn't public yet
        async Task<SocialCampaignResponse> CampaignAsync(long websiteProjectId) => await (await Client.PostJsonAsync(
            "/api/social/campaigns", new { name = $"About {websiteProjectId}", websiteProjectId }, staff.AccessToken)).ReadAsync<SocialCampaignResponse>();
        (await CampaignAsync(shown.Id)).WebsiteProject!.PictureFileId.ShouldBe(card);
        (await CampaignAsync(hidden.Id)).WebsiteProject!.PictureFileId.ShouldBeNull();
        var campaigns = await (await Client.GetAsync("/api/social/campaigns", staff.AccessToken)).ReadAsync<SocialCampaignsResponse>();
        campaigns.Items.ShouldContain(c => c.WebsiteProject != null && c.WebsiteProject.Id == shown.Id && c.WebsiteProject.PictureFileId == card);

        var offered = await (await Client.GetAsync($"{Assets}/website-pictures", staff.AccessToken)).ReadAsync<List<WebsitePicturesProjectResponse>>();
        var project = offered.Single(p => p.WebsiteProjectId == shown.Id);
        project.Pictures.ShouldBe([new WebsitePictureResponse(card, "card", null, false), new WebsitePictureResponse(page, "page", "The villa at dusk", false)]);
        offered.SelectMany(p => p.Pictures).ShouldNotContain(p => p.FileId == draftCard || p.FileId == draftPage);

        // a draft's pictures aren't public yet, so they aren't social media's to take
        await (await Client.PostJsonAsync($"{Assets}/website-pictures/import", new { fileIds = new[] { draftCard } }, staff.AccessToken))
            .ShouldFailWithAsync(400, ErrorCodes.ValidationFailed);

        var brought = await (await Client.PostJsonAsync($"{Assets}/website-pictures/import", new { fileIds = new[] { card, page } }, staff.AccessToken))
            .ReadAsync<List<SocialAssetResponse>>();
        brought.Select(a => a.Name).ShouldBe([$"{title} (card picture)", $"{title} (page picture)"]);
        brought.ShouldAllBe(a => a.Source == SocialAssetSource.Website && a.Status == SocialAssetStatus.Processing);
        brought[1].Note.ShouldBe("The villa at dusk");

        await PrepareAllAsync();
        var ready = (await DetailAsync(staff, brought[0].Id)).Asset;
        ready.Status.ShouldBe(SocialAssetStatus.Ready);
        (ready.Width, ready.Height).ShouldBe((640, 480));

        // the library already has them
        (await (await Client.PostJsonAsync($"{Assets}/website-pictures/import", new { fileIds = new[] { card, page } }, staff.AccessToken))
            .ReadAsync<List<SocialAssetResponse>>()).ShouldBeEmpty();
        var again = await (await Client.GetAsync($"{Assets}/website-pictures", staff.AccessToken)).ReadAsync<List<WebsitePicturesProjectResponse>>();
        again.Single(p => p.WebsiteProjectId == shown.Id).Pictures.ShouldAllBe(p => p.Imported);
    }

    [Fact]
    public async Task The_clean_up_removes_media_kept_past_its_days_and_uploads_left_unfinished()
    {
        var (_, staff) = await PeopleAsync();
        var old = await UploadAsync(staff, "old.jpg", Jpeg(300, 200));
        var recent = await UploadAsync(staff, "recent.jpg", Jpeg(300, 200));
        await PrepareAllAsync();
        var oldThumbnail = (await DetailAsync(staff, old.Id)).Asset.ThumbnailUrl!;
        var abandoned = await StartedAsync(staff, "abandoned.jpg", 5_000);
        var live = await StartedAsync(staff, "live.jpg", 5_000);

        await using (var db = api.Database.CreateContext())
        {
            await db.SocialAssets.Where(a => a.Id == old.Id).ExecuteUpdateAsync(s => s.SetProperty(a => a.CreatedAt, DateTime.UtcNow.AddDays(-91)));
            await db.SocialAssets.Where(a => a.Id == recent.Id).ExecuteUpdateAsync(s => s.SetProperty(a => a.CreatedAt, DateTime.UtcNow.AddDays(-89)));
            await db.SocialUploads.Where(u => u.Id == abandoned.UploadId).ExecuteUpdateAsync(s => s.SetProperty(u => u.LastActivityAt, DateTime.UtcNow.AddHours(-25)));
        }

        (await CleanUpAsync()).ShouldBeGreaterThanOrEqualTo(2);

        await (await Client.GetAsync($"{Assets}/{old.Id}", staff.AccessToken)).ShouldFailWithAsync(404, ErrorCodes.NotFound);
        ((int)(await Client.GetAsync(oldThumbnail)).StatusCode).ShouldBe(404);
        (await DetailAsync(staff, recent.Id)).Asset.Status.ShouldBe(SocialAssetStatus.Ready);
        await (await CompleteAsync(staff, abandoned.UploadId)).ShouldFailWithAsync(404, ErrorCodes.NotFound);
        // one still on its way is left alone
        (await Client.PostJsonAsync($"{Assets}/uploads/{live.UploadId}/parts", new { partNumbers = new[] { 1 } }, staff.AccessToken))
            .IsSuccessStatusCode.ShouldBeTrue();
    }
}
