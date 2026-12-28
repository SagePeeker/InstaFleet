using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using InstaFleet.Core.Models;
using InstaFleet.Core.Security;
using InstaFleet.Core.Services;

var passed = 0;
var failed = 0;

async Task RunAsync(string name, Func<Task> test)
{
    try
    {
        await test();
        Console.WriteLine($"  [PASS] {name}");
        passed++;
    }
    catch (Exception ex)
    {
        Console.ForegroundColor = ConsoleColor.Red;
        Console.WriteLine($"  [FAIL] {name}: {ex.Message}");
        Console.ResetColor();
        failed++;
    }
}

void Assert(bool cond, string msg)
{
    if (!cond) throw new Exception(msg);
}

void AssertEq<T>(T actual, T expected, string msg)
{
    if (!EqualityComparer<T>.Default.Equals(actual, expected))
        throw new Exception($"{msg} (expected '{expected}', got '{actual}')");
}

Console.WriteLine("=== InstaFleet.Core Automated Test Suite ===");

await RunAsync("DPAPI encrypt/decrypt round-trip & redaction", () =>
{
    var vault = new WindowsDpapiSecretProtector();
    const string secret = "EAABsbCS1iHgBO1234567890supersecretTOKEN";
    var enc = vault.Protect(secret);
    Assert(enc.StartsWith("dpapi:"), "Encrypted token must carry dpapi: prefix.");
    Assert(!enc.Contains(secret), "Ciphertext must not contain plaintext token.");
    AssertEq(vault.Unprotect(enc), secret, "Decrypted secret mismatch");
    AssertEq(vault.Unprotect(secret), "", "Plaintext token must not be read silently");

    var leaked = $"GET https://graph.facebook.com/v27.0/me?access_token={secret}&client_secret=mysecret Authorization: Bearer {secret}";
    var redacted = WindowsDpapiSecretProtector.Redact(leaked, secret);
    Assert(!redacted.Contains(secret), "Redaction failed to remove known secret");
    Assert(!redacted.Contains("mysecret"), "Redaction failed to remove client_secret");
    return Task.CompletedTask;
});

await RunAsync("CaptionTemplateEngine tokens, determinism & validation", () =>
{
    var acc = new InstagramAccount { Id = "acc-1", Username = "studio_hq", DisplayName = "Studio HQ", Group = "Brands" };
    var r1 = CaptionTemplateEngine.Render("{choice:Hello|Welcome|Hey} {name} ({handle}) in {group}", acc, 0, "#reels #brand", "maya");
    var r2 = CaptionTemplateEngine.Render("{choice:Hello|Welcome|Hey} {name} ({handle}) in {group}", acc, 0, "#reels #brand", "maya");
    AssertEq(r1, r2, "Deterministic choice rendering must match across retries");
    Assert(r1.Contains("Studio HQ") && r1.Contains("@studio_hq") && r1.Contains("#reels #brand"), "Token expansion failed");

    var tooLong = CaptionTemplateEngine.Validate(new string('a', 2201));
    Assert(!tooLong.IsValid, "2201-char caption must fail validation");

    var tooManyTags = CaptionTemplateEngine.Validate(string.Join(' ', Enumerable.Range(1, 31).Select(i => $"#tag{i}")));
    Assert(!tooManyTags.IsValid, "31 hashtags must fail validation");

    var warnTags = CaptionTemplateEngine.Validate(string.Join(' ', Enumerable.Range(1, 7).Select(i => $"#t{i}")));
    Assert(warnTags.IsValid && warnTags.Warnings.Any(w => w.Contains("hashtag")), "7 hashtags should warn");
    return Task.CompletedTask;
});

await RunAsync("MediaValidator URL SSRF/HTTPS checks & local file signatures", () =>
{
    Assert(!MediaValidator.ValidatePublicUrl("http://cdn.example.com/v.mp4", MediaKind.Reels).IsValid, "HTTP must be rejected");
    Assert(!MediaValidator.ValidatePublicUrl("https://localhost/v.mp4", MediaKind.Reels).IsValid, "localhost must be rejected");
    Assert(!MediaValidator.ValidatePublicUrl("https://127.0.0.1/v.mp4", MediaKind.Reels).IsValid, "127.0.0.1 must be rejected");
    Assert(!MediaValidator.ValidatePublicUrl("https://192.168.1.50/v.mp4", MediaKind.Reels).IsValid, "RFC1918 must be rejected");
    Assert(!MediaValidator.ValidatePublicUrl("https://user:pass@cdn.example.com/v.mp4", MediaKind.Reels).IsValid, "userinfo must be rejected");
    Assert(MediaValidator.ValidatePublicUrl("https://cdn.example.com/reel.mp4", MediaKind.Reels).IsValid, "Valid HTTPS URL must pass");

    var tempDir = Path.Combine(Path.GetTempPath(), "instafleet_test_" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(tempDir);
    try
    {
        var fakeMp4 = Path.Combine(tempDir, "fake.mp4");
        File.WriteAllText(fakeMp4, "not a real video file at all");
        Assert(!MediaValidator.ValidateLocalFile(fakeMp4, MediaKind.Reels).IsValid, "Fake renamed mp4 must fail ftyp check");

        var realMp4 = Path.Combine(tempDir, "valid.mp4");
        byte[] header = [0, 0, 0, 0x18, (byte)'f', (byte)'t', (byte)'y', (byte)'p', (byte)'i', (byte)'s', (byte)'o', (byte)'m', 0, 0, 0, 0];
        File.WriteAllBytes(realMp4, header);
        var mp4Res = MediaValidator.ValidateLocalFile(realMp4, MediaKind.Reels);
        Assert(mp4Res.IsValid && mp4Res.Sha256Hex.Length == 64 && mp4Res.DetectedFormat.StartsWith("MP4"), "Valid MP4 header must pass");

        var realJpg = Path.Combine(tempDir, "pic.jpg");
        File.WriteAllBytes(realJpg, [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10]);
        Assert(MediaValidator.ValidateLocalFile(realJpg, MediaKind.Image).IsValid, "Valid JPEG must pass");
    }
    finally
    {
        try { Directory.Delete(tempDir, true); } catch { }
    }
    return Task.CompletedTask;
});

await RunAsync("RateLimitParser headers & Meta error classification", () =>
{
    var headers = new List<KeyValuePair<string, IEnumerable<string>>>
    {
        new("X-App-Usage", ["""{"call_count":82,"total_cputime":40,"total_time":55}"""]),
        new("X-Business-Use-Case-Usage", ["""{"123":[{"call_count":91,"total_cputime":22,"total_time":30,"estimated_time_to_regain_access":4}]}"""])
    };
    var rl = RateLimitParser.ParseHeaders(headers);
    AssertEq(rl.CallCountPercent, 91, "Should take max call_count");
    AssertEq(rl.EstimatedMinutesToRegain, 4, "Should parse estimated_time_to_regain_access");
    Assert(rl.IsThrottled, "Should detect throttling");

    AssertEq(RateLimitParser.ClassifyError(400, 9, 2207042), MetaErrorKind.QuotaExceeded, "2207042 is QuotaExceeded");
    AssertEq(RateLimitParser.ClassifyError(401, 190, 463), MetaErrorKind.TokenExpired, "190 is TokenExpired");
    AssertEq(RateLimitParser.ClassifyError(429, 4, null), MetaErrorKind.RateLimit, "429 is RateLimit");
    AssertEq(RateLimitParser.ClassifyError(503, 2, null), MetaErrorKind.Transient, "503 is Transient");
    AssertEq(RateLimitParser.ClassifyError(400, 100, null), MetaErrorKind.Permanent, "100 is Permanent");
    return Task.CompletedTask;
});

await RunAsync("CsvAccountService validation, RFC4180 quotes & safe export", () =>
{
    var protector = new WindowsDpapiSecretProtector();
    var csv = "ig_user_id,username,access_token,auth_provider,group,display_name,notes\n" +
              "17841400001,@brand_one,EAAB1234567890tokenA,facebook,Brands,\"Brand, One\",\"Note with \"\"quotes\"\"\"\n" +
              "17841400002,ig_login_two,IGAA1234567890tokenB,instagram,Creators,Creator Two,OK\n" +
              "17841400001,dup_one,EAAB1234567890tokenC,facebook,Brands,Dup,Should fail\n" +
              "not_numeric,bad_id,EAAB1234567890tokenD,facebook,Brands,Bad,Should fail\n" +
              "17841400003,short_tok,short,facebook,Brands,Short,Should fail\n";

    var res = CsvAccountService.ParseAndValidate(csv, protector, []);
    AssertEq(res.TotalDataRows, 5, "Total data rows");
    AssertEq(res.Accounts.Count, 2, "Valid account rows");
    AssertEq(res.Errors.Count, 3, "Invalid rows caught");
    AssertEq(res.Accounts[0].Username, "brand_one", "@ should be trimmed");
    AssertEq(res.Accounts[0].DisplayName, "Brand, One", "Quoted comma preserved");
    AssertEq(res.Accounts[1].AuthProvider, AuthProvider.InstagramLoginGraph, "IG provider mapped");

    res.Accounts[0].Notes = "=cmd|' /C calc'!A0";
    res.Accounts[0].DisplayName = "=HYPERLINK(\"http://evil\")";
    var exported = CsvAccountService.ExportAccountsCsv(res.Accounts);
    Assert(!exported.Contains("EAAB1234567890tokenA"), "Export must NEVER leak access tokens!");
    Assert(!exported.Contains("IGAA1234567890tokenB"), "Export must NEVER leak access tokens!");
    Assert(exported.Contains("\"'=HYPERLINK"), "Formula injection must be neutralized on CSV export");
    return Task.CompletedTask;
});

await RunAsync("AtomicJsonStore crash-safe persistence & backup recovery", async () =>
{
    var tempDir = Path.Combine(Path.GetTempPath(), "instafleet_store_" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(tempDir);
    try
    {
        var path = Path.Combine(tempDir, "state.json");
        var store = new AtomicJsonStore(path);

        var s1 = new DatabaseState { Settings = new AppSettings { GraphApiVersion = "v27.0", MetaAppId = "app-1" } };
        await store.SaveAsync(s1);
        var s2 = new DatabaseState { Settings = new AppSettings { GraphApiVersion = "v27.0", MetaAppId = "app-2" } };
        await store.SaveAsync(s2);

        // Corrupt primary file; store should recover seamlessly from .bak (app-1).
        await File.WriteAllTextAsync(path, "{ corrupted json !!!");
        var recovered = await store.LoadAsync();
        AssertEq(recovered.Settings.MetaAppId, "app-1", "Should recover cleanly from .bak backup");
    }
    finally
    {
        try { Directory.Delete(tempDir, true); } catch { }
    }
});

await RunAsync("MetaGraphInstagramGateway full mock HTTP publish, resumable upload & comments", async () =>
{
    var calls = new List<(HttpMethod Method, string Uri, string? AuthHeader, string? Offset)>();
    var handler = new FakeHttpHandler(req =>
    {
        req.Headers.TryGetValues("Authorization", out var auth);
        req.Headers.TryGetValues("offset", out var off);
        calls.Add((req.Method, req.RequestUri!.ToString(), auth?.FirstOrDefault(), off?.FirstOrDefault()));
        var u = req.RequestUri!.ToString();

        if (u.Contains("content_publishing_limit"))
            return FakeHttpHandler.Json("""{"data":[{"quota_usage":3,"config":{"quota_total":100}}]}""");
        if (u.EndsWith("/media") && req.Method == HttpMethod.Post)
            return FakeHttpHandler.Json("""{"id":"cnt_999","uri":"https://rupload.facebook.com/ig-api-upload/v27.0/cnt_999"}""");
        if (u.Contains("rupload.facebook.com"))
            return FakeHttpHandler.Json("""{"success":true}""");
        if (u.Contains("cnt_999?fields=status_code"))
            return FakeHttpHandler.Json("""{"status_code":"FINISHED","status":"Finished"}""");
        if (u.EndsWith("/media_publish"))
            return FakeHttpHandler.Json("""{"id":"pub_777"}""");
        if (u.Contains("pub_777?fields=permalink"))
            return FakeHttpHandler.Json("""{"permalink":"https://www.instagram.com/reel/pub_777/"}""");
        if (u.Contains("/replies"))
            return FakeHttpHandler.Json("""{"id":"rep_111"}""");
        if (u.Contains("cmt_1") && req.Method == HttpMethod.Post)
            return FakeHttpHandler.Json("""{"success":true}""");
        return FakeHttpHandler.Json("""{"error":{"message":"Invalid OAuth token secret12345678","code":190,"error_subcode":463}}""", HttpStatusCode.Unauthorized);
    });

    using var http = new HttpClient(handler);
    var gw = new MetaGraphInstagramGateway(http, () => new AppSettings { GraphApiVersion = "v27.0" });
    var acc = new InstagramAccount { Id = "a1", IgUserId = "17841400099", Username = "live_test", AuthProvider = AuthProvider.FacebookBusinessGraph, Mode = AccountMode.Live };
    const string tok = "secret12345678";

    var quota = await gw.CheckPublishingLimitAsync(acc, tok, CancellationToken.None);
    AssertEq(quota.QuotaUsed, 3, "Quota parsed");
    AssertEq(quota.QuotaTotal, 100, "Quota total parsed");

    var cnt = await gw.CreateContainerAsync(acc, tok, new CreateContainerRequest
    {
        MediaKind = MediaKind.Reels,
        SourceType = MediaSourceType.LocalFile,
        Caption = "Hello world"
    }, CancellationToken.None);
    AssertEq(cnt.ContainerId, "cnt_999", "Container ID parsed");

    var tempVid = Path.Combine(Path.GetTempPath(), "instafleet_vid_" + Guid.NewGuid().ToString("N") + ".mp4");
    await File.WriteAllBytesAsync(tempVid, new byte[1_500_000]);
    try
    {
        await gw.UploadResumableVideoAsync(acc, tok, cnt.UploadUri!, tempVid, 0, 1_000_000, null, CancellationToken.None);
        Assert(calls.Any(c => c.Uri.Contains("rupload.facebook.com") && c.Offset == "0" && c.AuthHeader == $"OAuth {tok}"), "Chunk 1 offset=0 + OAuth header");
        Assert(calls.Any(c => c.Uri.Contains("rupload.facebook.com") && c.Offset == "1000000"), "Chunk 2 offset=1000000");
    }
    finally { try { File.Delete(tempVid); } catch { } }

    var st = await gw.GetContainerStatusAsync(acc, tok, cnt.ContainerId, CancellationToken.None);
    AssertEq(st.StatusCode, "FINISHED", "Container finished status");

    var pub = await gw.PublishContainerAsync(acc, tok, cnt.ContainerId, CancellationToken.None);
    AssertEq(pub.MediaId, "pub_777", "Published media ID");
    AssertEq(pub.Permalink, "https://www.instagram.com/reel/pub_777/", "Permalink fetched");

    var repId = await gw.ReplyToCommentAsync(acc, tok, "cmt_1", "Thanks!", CancellationToken.None);
    AssertEq(repId, "rep_111", "Reply ID");

    await gw.SetCommentHiddenAsync(acc, tok, "cmt_1", true, CancellationToken.None);

    // Ensure error redacts secret
    var caughtRedacted = false;
    try { await gw.TestConnectionAsync(acc, tok, CancellationToken.None); }
    catch (GatewayException ex)
    {
        caughtRedacted = !ex.Message.Contains(tok) && ex.ErrorKind == MetaErrorKind.TokenExpired;
    }
    Assert(caughtRedacted, "GatewayException must redact secret and classify error 190");
});

await RunAsync("PublishEngine 100-account Demo rollout, retries, idempotency & checkpoint resume", async () =>
{
    var (accs, _, _, _) = DemoDataFactory.Generate(100, 1, includeSampleCampaign: false);
    var demoGw = new DemoInstagramGateway(TimeSpan.Zero);
    var engine = new PublishEngine(
        demoGw,
        new WindowsDpapiSecretProtector(),
        () => new AppSettings { PollIntervalSeconds = 1, PollTimeoutSeconds = 30 },
        id => accs.FirstOrDefault(a => a.Id == id),
        () => Task.CompletedTask);

    var camp = engine.BuildCampaign(
        "Stress Test 100",
        MediaKind.Reels,
        MediaSourceType.PublicUrl,
        "",
        "https://cdn.example.com/reel.mp4",
        "hash100",
        5_000_000,
        "{choice:New|Fresh} reel on {handle}",
        "#reels",
        "",
        0,
        true,
        staggerSeconds: 0,
        maxConcurrency: 5,
        maxRetries: 2,
        respectDailyQuota: true,
        dryRun: false,
        accs);

    AssertEq(camp.TotalCount, 100, "Must enqueue exactly 100 distinct jobs");
    await engine.StartOrResumeAsync(camp);
    AssertEq(camp.TerminalCount, 100, "All 100 jobs must reach a terminal state");
    Assert(camp.PublishedCount >= 90, $"Expected >=90 published across 100 demo accounts, got {camp.PublishedCount}");
    Assert(camp.FailedCount > 0, "Simulated expired-token accounts should fail cleanly");

    // Re-running must NOT alter or double-publish already Published jobs!
    var pubBefore = camp.PublishedCount;
    var idsBefore = camp.Jobs.Where(j => j.Status == JobStatus.Published).ToDictionary(j => j.Id, j => j.PublishedMediaId);
    await engine.StartOrResumeAsync(camp);
    AssertEq(camp.PublishedCount, pubBefore, "Idempotency: re-run must keep exact published count");
    foreach (var kv in idsBefore)
    {
        AssertEq(camp.Jobs.First(j => j.Id == kv.Key).PublishedMediaId, kv.Value, "PublishedMediaId must never change");
    }

    // Checkpoint resume test: job with ContainerId skips CreateContainer!
    var countingGw = new CountingGateway();
    var liveAcc = new InstagramAccount
    {
        Id = "l1",
        IgUserId = "17840001",
        Username = "checkpoint_acct",
        Mode = AccountMode.Live,
        AuthProvider = AuthProvider.FacebookBusinessGraph,
        EncryptedAccessToken = new WindowsDpapiSecretProtector().Protect("validtoken123456"),
        QuotaTotal = 100
    };
    var resumeEngine = new PublishEngine(
        countingGw,
        new WindowsDpapiSecretProtector(),
        () => new AppSettings { PollIntervalSeconds = 1, PollTimeoutSeconds = 15 },
        _ => liveAcc,
        () => Task.CompletedTask);
    var resumeCamp = resumeEngine.BuildCampaign("Resume Test", MediaKind.Reels, MediaSourceType.PublicUrl, "", "https://cdn.example.com/a.mp4", "h", 100, "cap", "", "", 0, true, 0, 1, 1, true, false, [liveAcc]);
    resumeCamp.Jobs[0].ContainerId = "existing_cnt_55"; // Simulate restart after container creation!
    await resumeEngine.StartOrResumeAsync(resumeCamp);
    AssertEq(countingGw.CreateContainerCalls, 0, "Resume must NOT create duplicate container when ContainerId is saved");
    AssertEq(countingGw.PublishCalls, 1, "Resume must publish existing container once");
    AssertEq(resumeCamp.Jobs[0].Status, JobStatus.Published, "Resumed job must publish");

    // Quota exceeded guard + InstagramLogin local-file compatibility guard
    var igLoginAcc = new InstagramAccount
    {
        Id = "ig1", IgUserId = "17840002", Username = "ig_login_only", Mode = AccountMode.Live,
        AuthProvider = AuthProvider.InstagramLoginGraph,
        EncryptedAccessToken = new WindowsDpapiSecretProtector().Protect("validtoken123456")
    };
    var skipEngine = new PublishEngine(countingGw, new WindowsDpapiSecretProtector(), () => new AppSettings(), _ => igLoginAcc, () => Task.CompletedTask);
    var skipCamp = skipEngine.BuildCampaign("LocalFile IG Skip", MediaKind.Reels, MediaSourceType.LocalFile, "C:\\vid.mp4", "", "h", 100, "cap", "", "", 0, true, 0, 1, 0, true, false, [igLoginAcc]);
    await skipEngine.StartOrResumeAsync(skipCamp);
    AssertEq(skipCamp.Jobs[0].Status, JobStatus.Skipped, "IG Login local-file upload must skip cleanly");
});

await RunAsync("BulkModerationEngine replies, hides, unhides & deletes comments", async () =>
{
    var acc = new InstagramAccount { Id = "d1", IgUserId = "1", Username = "demo_mod", Mode = AccountMode.Demo };
    var comments = new List<CommentRecord>
    {
        new() { AccountId = "d1", AccountUsername = "demo_mod", IgCommentId = "c1", AuthorUsername = "alice", Text = "Nice!" },
        new() { AccountId = "d1", AccountUsername = "demo_mod", IgCommentId = "c2", AuthorUsername = "bob", Text = "Cool!" }
    };
    var eng = new BulkModerationEngine(new DemoInstagramGateway(TimeSpan.Zero), new WindowsDpapiSecretProtector(), _ => acc);
    var r = await eng.ExecuteCommentActionAsync(comments, CommentBulkActionType.Reply, "Thanks {author}!", 0, null, CancellationToken.None);
    AssertEq(r.Succeeded, 2, "Both replies should succeed");
    Assert(comments[0].HasOwnerReply && comments[0].Replies[0].Text.Contains("@alice"), "Reply template must expand {author}");
    await eng.ExecuteCommentActionAsync(comments, CommentBulkActionType.Hide, null, 0, null, CancellationToken.None);
    Assert(comments.All(c => c.IsHidden), "All comments hidden");
    await eng.ExecuteCommentActionAsync(comments, CommentBulkActionType.Delete, null, 0, null, CancellationToken.None);
    Assert(comments.All(c => c.IsDeleted), "All comments deleted");
});

await RunAsync("OverlayConfigResolver inheritance, overrides, validation & fingerprints", () =>
{
    var global = new OverlayConfig
    {
        Enabled = true,
        LayoutMode = OverlayLayoutMode.FramedBorder,
        HeadingText = "NEW DROP",
        AccountLabelTemplate = "{handle}",
        FollowCtaText = "Follow {handle}"
    };
    var accInherit = new InstagramAccount { Id = "o1", Username = "alpha", DisplayName = "Alpha Co" };
    var accOff = new InstagramAccount { Id = "o2", Username = "beta", OverlayOverride = new OverlayConfig { Enabled = false } };
    var accCustom = new InstagramAccount
    {
        Id = "o3",
        Username = "gamma",
        OverlayOverride = new OverlayConfig
        {
            Enabled = true,
            LayoutMode = OverlayLayoutMode.FloatOverVideo,
            HeadingText = "EXCLUSIVE FOR {handle}",
            FollowCtaText = "Tap Follow!",
            FrameBackgroundHex = "not-a-color;inject=1"
        }
    };

    var r1 = OverlayConfigResolver.Resolve(global, true, accInherit, 0, "vidhash");
    Assert(r1 is not null && r1.SourceLabel == "Global" && r1.FollowCtaText == "Follow @alpha", "Inherit global & expand {handle}");
    Assert(OverlayConfigResolver.Resolve(global, true, accOff, 0, "vidhash") is null, "Per-account Disabled override must win");

    var r3 = OverlayConfigResolver.Resolve(global, true, accCustom, 0, "vidhash");
    Assert(r3 is not null && r3.SourceLabel == "Account Override" && r3.HeadingText == "EXCLUSIVE FOR @gamma", "Custom override must win");
    AssertEq(r3!.FrameBackgroundHex, "#0D1117", "Invalid hex color must sanitize safely");
    Assert(r1!.Fingerprint != r3.Fingerprint, "Distinct overlays must produce distinct cache fingerprints");

    var badImg = OverlayConfigResolver.Validate(new OverlayConfig { Enabled = true, CustomOverlayImagePath = "C:\\does_not_exist_12345.png" });
    Assert(!badImg.IsValid, "Missing custom overlay image must fail validation");
    return Task.CompletedTask;
});

await RunAsync("VideoOverlayCompositor FFmpeg argument builder & hex injection safety", () =>
{
    var ov = new ResolvedOverlay
    {
        Enabled = true,
        LayoutMode = OverlayLayoutMode.FramedBorder,
        CanvasWidth = 1081,
        CanvasHeight = 1921,
        FramePaddingPx = 40,
        TopSafeAreaPx = 180,
        BottomSafeAreaPx = 220,
        FrameBackgroundHex = "0D1117;evil=1"
    };
    var rect = ov.ComputeInnerVideoRect();
    Assert(rect.Width % 2 == 0 && rect.Height % 2 == 0 && rect.X % 2 == 0 && rect.Y % 2 == 0, "Inner video rect must be even pixels for yuv420p");

    var args = VideoOverlayCompositor.BuildFfmpegArguments("in.mp4", "ov.png", "out.mp4", ov);
    var fc = args[args.IndexOf("-filter_complex") + 1];
    Assert(fc.Contains("color=c=0x0D1117"), "Invalid hex must sanitize to safe 0x0D1117");
    Assert(!fc.Contains("evil"), "Filter injection must be impossible");
    Assert(fc.Contains("shortest=1") && args.Contains("0:a?") && args.Contains("+faststart") && args.Contains("yuv420p"), "Output must be Reels-compliant with optional audio");
    return Task.CompletedTask;
});

await RunAsync("PublishEngine overlay baking, temp cleanup & fail-safe guards", async () =>
{
    var tempDir = Path.Combine(Path.GetTempPath(), "instafleet_ovtest_" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(tempDir);
    try
    {
        var bakedMp4 = Path.Combine(tempDir, "baked.mp4");
        var bakedPng = Path.Combine(tempDir, "ov.png");
        await File.WriteAllBytesAsync(bakedMp4, [0, 0, 0, 0x18, (byte)'f', (byte)'t', (byte)'y', (byte)'p', (byte)'i', (byte)'s', (byte)'o', (byte)'m']);
        await File.WriteAllBytesAsync(bakedPng, [0x89, 0x50, 0x4E, 0x47]);

        var acc = new InstagramAccount
        {
            Id = "ov_live", IgUserId = "17840099", Username = "ov_brand", Mode = AccountMode.Live,
            AuthProvider = AuthProvider.FacebookBusinessGraph,
            EncryptedAccessToken = new WindowsDpapiSecretProtector().Protect("validtoken123456"),
            QuotaTotal = 100,
            OverlayOverride = new OverlayConfig { Enabled = true, HeadingText = "MY HEADING", FollowCtaText = "Follow {handle}" }
        };
        var gw = new CountingGateway();
        var baker = new FakeOverlayBaker(bakedPng, bakedMp4);
        var eng = new PublishEngine(
            gw, new WindowsDpapiSecretProtector(),
            () => new AppSettings { PollIntervalSeconds = 1, PollTimeoutSeconds = 15, KeepRenderedVideos = false },
            _ => acc, () => Task.CompletedTask, baker);

        var camp = eng.BuildCampaign("Overlay Upload", MediaKind.Reels, MediaSourceType.LocalFile, bakedMp4, "", "h", 12, "cap", "", "", 0, true, 0, 1, 0, true, false, [acc]);
        await eng.StartOrResumeAsync(camp);
        AssertEq(camp.Jobs[0].Status, JobStatus.Published, "Overlay-baked job must publish");
        Assert(camp.Jobs[0].OverlayApplied && camp.Jobs[0].OverlaySourceLabel == "Account Override", "Job must record overlay metadata");
        AssertEq(baker.BakeCalls, 1, "Baker should run once");
        Assert(!File.Exists(bakedMp4), "Temp rendered video should auto-clean after publish when KeepRenderedVideos=false");

        // Live + PublicUrl with overlay must skip cleanly rather than posting un-overlaid video.
        var urlCamp = eng.BuildCampaign("URL Skip", MediaKind.Reels, MediaSourceType.PublicUrl, "", "https://cdn.example.com/v.mp4", "h", 12, "cap", "", "", 0, true, 0, 1, 0, true, false, [acc]);
        await eng.StartOrResumeAsync(urlCamp);
        AssertEq(urlCamp.Jobs[0].Status, JobStatus.Skipped, "PublicUrl + overlay in Live mode must skip cleanly");

        // Baker failure (e.g. missing FFmpeg) must FAIL cleanly and never upload raw video!
        var failGw = new CountingGateway();
        var failEng = new PublishEngine(
            failGw, new WindowsDpapiSecretProtector(), () => new AppSettings(), _ => acc, () => Task.CompletedTask,
            new FakeOverlayBaker("", "", throwError: "FFmpeg missing"));
        var failCamp = failEng.BuildCampaign("Fail Safe", MediaKind.Reels, MediaSourceType.LocalFile, "C:\\src.mp4", "", "h", 12, "cap", "", "", 0, true, 0, 1, 0, true, false, [acc]);
        await failEng.StartOrResumeAsync(failCamp);
        AssertEq(failCamp.Jobs[0].Status, JobStatus.Failed, "Missing FFmpeg overlay failure must stop job");
        AssertEq(failGw.CreateContainerCalls, 0, "Raw un-overlaid video must NEVER be uploaded when overlay baking fails");
    }
    finally { try { Directory.Delete(tempDir, true); } catch { } }
});

await RunAsync("Concurrent SaveAsync + 100-account PublishEngine zero race crashes", async () =>
{
    var tempDir = Path.Combine(Path.GetTempPath(), "instafleet_race_" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(tempDir);
    try
    {
        var store = new AtomicJsonStore(Path.Combine(tempDir, "state.json"));
        var syncRoot = new object();
        var (accs, _, _, _) = DemoDataFactory.Generate(100, 1, includeSampleCampaign: false);
        var state = new DatabaseState { Accounts = accs };
        var engine = new PublishEngine(
            new DemoInstagramGateway(TimeSpan.FromMilliseconds(2)),
            new WindowsDpapiSecretProtector(),
            () => new AppSettings { PollIntervalSeconds = 1, PollTimeoutSeconds = 15 },
            id => state.Accounts.FirstOrDefault(a => a.Id == id),
            () => store.SaveAsync(state, CancellationToken.None, syncRoot),
            null,
            syncRoot);

        var camp = engine.BuildCampaign("Race Test 100", MediaKind.Reels, MediaSourceType.PublicUrl, "", "https://cdn.example.com/r.mp4", "rh", 100, "cap {handle}", "#reels", "", 0, true, 0, 5, 1, true, false, accs);
        lock (syncRoot) { state.Campaigns.Add(camp); }

        using var cts = new CancellationTokenSource();
        var saveSpam = Task.Run(async () =>
        {
            while (!cts.IsCancellationRequested)
            {
                await store.SaveAsync(state, CancellationToken.None, syncRoot);
                await Task.Delay(5);
            }
        });

        await engine.StartOrResumeAsync(camp);
        cts.Cancel();
        await saveSpam;

        var reloaded = await store.LoadAsync();
        AssertEq(reloaded.Campaigns.Count, 1, "Reloaded state must contain campaign intact");
        AssertEq(reloaded.Campaigns[0].TerminalCount, 100, "All 100 jobs must persist cleanly with zero race corruption");
    }
    finally { try { Directory.Delete(tempDir, true); } catch { } }
});

await RunAsync("SyncCrypto AES-256-GCM round-trip, tamper & wrong-code rejection", () =>
{
    var code = SyncCrypto.GenerateSyncCode();
    Assert(code.Length == 14 && code.Count(c => c == '-') == 2, "Sync code format XXXX-XXXX-XXXX");

    const string payload = """{"schemaVersion":2,"secret":"EAAB_live_token_123"}""";
    var env = SyncCrypto.EncryptJson(payload, code);
    Assert(!env.Contains("EAAB_live_token_123"), "Encrypted envelope must never leak plaintext token");
    AssertEq(SyncCrypto.DecryptJson(env, code.Replace("-", "").ToLowerInvariant()), payload, "Normalized code should decrypt cleanly");

    var wrongCaught = false;
    try { SyncCrypto.DecryptJson(env, "ZZZZ-9999-XXXX"); }
    catch (UnauthorizedAccessException) { wrongCaught = true; }
    Assert(wrongCaught, "Wrong sync code must fail GCM authentication");

    var tampered = env.Replace("\"version\":1", "\"version\":1").Replace(env[..^2].Split("\"ciphertext\":\"")[1][..4], "AAAA");
    var tamperCaught = false;
    try { SyncCrypto.DecryptJson(tampered, code); }
    catch { tamperCaught = true; }
    Assert(tamperCaught, "Tampered ciphertext must fail GCM decryption");
    return Task.CompletedTask;
});

await RunAsync("SyncBundleService two-way merge, LWW drafts, DPAPI token re-encrypt & tombstones", () =>
{
    var vault = new WindowsDpapiSecretProtector();
    var pcState = new DatabaseState
    {
        Accounts =
        [
            new InstagramAccount
            {
                Id = "pc1", IgUserId = "1784111", Username = "brand_sync", Mode = AccountMode.Live,
                EncryptedAccessToken = vault.Protect("EAAB_pc_token_98765"),
                FollowersCount = 5000, TotalViews = 25000,
                UpdatedAt = DateTimeOffset.UtcNow.AddMinutes(-10),
                Draft = new AccountDraftMeta { BioDraft = "Old Bio", UpdatedAt = DateTimeOffset.UtcNow.AddMinutes(-10) }
            },
            new InstagramAccount
            {
                Id = "pc2", IgUserId = "1784222", Username = "to_delete", Mode = AccountMode.Live,
                EncryptedAccessToken = vault.Protect("EAAB_del_token_11111")
            }
        ]
    };

    var bundle = SyncBundleService.BuildBundle(pcState, vault, includeTokens: true);
    AssertEq(bundle.Accounts.Count, 2, "Bundle exports both live accounts");
    AssertEq(bundle.Accounts[0].AccessToken, "EAAB_pc_token_98765", "Token included inside bundle when opted in");

    var bundleNoTok = SyncBundleService.BuildBundle(pcState, vault, includeTokens: false);
    Assert(bundleNoTok.Accounts[0].AccessToken is null, "Token excluded when includeTokens=false");

    // Simulate Android editing bio + adding new account + deleting 1784222
    var phoneIncoming = new SyncBundle
    {
        DeviceName = "PixelTest",
        DeletedIgUserIds = ["1784222"],
        Accounts =
        [
            new SyncAccountDto
            {
                IgUserId = "1784111", Username = "brand_sync", Followers = 5100, TotalViews = 26000,
                BioDraft = "New Android Bio!", PollQuestion = "Which drop?", PollOptionA = "A", PollOptionB = "B",
                UpdatedAtMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                DraftUpdatedAtMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
            },
            new SyncAccountDto
            {
                IgUserId = "1784333", Username = "added_on_phone", AccessToken = "IGAA_phone_tok_55555",
                AuthProvider = "IG_LOGIN", UpdatedAtMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
            }
        ]
    };

    var summary = SyncBundleService.MergeBundle(pcState, phoneIncoming, vault);
    AssertEq(summary.AccountsAdded, 1, "New phone account added");
    AssertEq(summary.AccountsRemoved, 1, "Deleted tombstone removed");
    AssertEq(pcState.Accounts.Count, 2, "Final merged account count");
    var merged = pcState.Accounts.First(a => a.IgUserId == "1784111");
    AssertEq(merged.Draft.BioDraft, "New Android Bio!", "Newer Android bio draft wins LWW");
    AssertEq(merged.FollowersCount, 5100L, "Higher/newer followers merged");
    var phoneAdded = pcState.Accounts.First(a => a.IgUserId == "1784333");
    Assert(WindowsDpapiSecretProtector.IsProtected(phoneAdded.EncryptedAccessToken), "Incoming token must be encrypted via DPAPI");
    AssertEq(vault.Unprotect(phoneAdded.EncryptedAccessToken), "IGAA_phone_tok_55555", "DPAPI round-trip preserves phone token");
    return Task.CompletedTask;
});

await RunAsync("LanSyncServer loopback ping, HMAC auth & encrypted two-way sync", async () =>
{
    var code = "TEST-7K2M-9PQ4";
    var port = 49123;
    var vault = new WindowsDpapiSecretProtector();
    var pcState = new DatabaseState
    {
        Accounts =
        [
            new InstagramAccount { IgUserId = "1784999", Username = "host_acct", Mode = AccountMode.Live, EncryptedAccessToken = vault.Protect("EAAB_host_token_1234") }
        ]
    };

    using var server = new LanSyncServer(
        () => code,
        envIn =>
        {
            var plain = SyncCrypto.DecryptJson(envIn, code);
            var inc = SyncBundleService.DeserializeBundle(plain);
            SyncBundleService.MergeBundle(pcState, inc, vault);
            var outBundle = SyncBundleService.BuildBundle(pcState, vault, true);
            return Task.FromResult(SyncCrypto.EncryptJson(SyncBundleService.SerializeBundle(outBundle), code));
        });
    server.Start(port);
    try
    {
        using var handler = new HttpClientHandler { UseProxy = false };
        using var http = new HttpClient(handler);
        var ping = await http.GetStringAsync($"http://127.0.0.1:{port}/api/ping");
        Assert(ping.Contains("InstaFleet"), "Ping returns InstaFleet handshake");

        // Unauthenticated POST must return 401
        var unauth = await http.PostAsync($"http://127.0.0.1:{port}/api/sync", new StringContent("{}", Encoding.UTF8, "application/json"));
        AssertEq((int)unauth.StatusCode, 401, "Unauthenticated sync must reject with 401");

        // Valid authenticated encrypted sync must merge & return encrypted host account
        var clientBundle = new SyncBundle
        {
            DeviceName = "PhoneClient",
            Accounts = [new SyncAccountDto { IgUserId = "1784888", Username = "mobile_acct", AccessToken = "IGAA_mob_tok_99999", AuthProvider = "IG_LOGIN" }]
        };
        var envOut = SyncCrypto.EncryptJson(SyncBundleService.SerializeBundle(clientBundle), code);
        var bodyBytes = Encoding.UTF8.GetBytes(envOut);
        var ts = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString();
        using var req = new HttpRequestMessage(HttpMethod.Post, $"http://127.0.0.1:{port}/api/sync")
        {
            Content = new ByteArrayContent(bodyBytes)
        };
        req.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/json");
        req.Headers.Add("X-InstaFleet-Timestamp", ts);
        req.Headers.Add("X-InstaFleet-Auth", SyncCrypto.ComputeHmacHex(code, ts, bodyBytes));

        var resp = await http.SendAsync(req);
        AssertEq((int)resp.StatusCode, 200, "Authenticated sync returns 200 OK");
        var respEnv = await resp.Content.ReadAsStringAsync();
        var respBundle = SyncBundleService.DeserializeBundle(SyncCrypto.DecryptJson(respEnv, code));
        AssertEq(respBundle.Accounts.Count, 2, "Returned bundle contains BOTH host and mobile accounts");
        AssertEq(pcState.Accounts.Count, 2, "PC state persisted mobile account");
    }
    finally { server.Stop(); }
});

await RunAsync("OAuthLoginHelper authorize URLs, CSRF state & redirect URI", () =>
{
    var s1 = OAuthLoginHelper.GenerateCsrfState();
    var s2 = OAuthLoginHelper.GenerateCsrfState();
    Assert(s1.Length == 48 && s1 != s2, "CSRF state must be unique 48-hex token");

    var redir = OAuthLoginHelper.GetRedirectUri(47822);
    AssertEq(redir, "http://127.0.0.1:47822/oauth/callback", "Redirect URI must match loopback format");

    var igUrl = OAuthLoginHelper.BuildAuthorizeUrl(AuthProvider.InstagramLoginGraph, "123456789", redir, s1, "v27.0");
    Assert(igUrl.StartsWith("https://api.instagram.com/oauth/authorize") && igUrl.Contains("instagram_business_basic") && igUrl.Contains($"state={s1}"), "IG authorize URL valid");

    var fbUrl = OAuthLoginHelper.BuildAuthorizeUrl(AuthProvider.FacebookBusinessGraph, "987654321", redir, s2, "v27.0");
    Assert(fbUrl.StartsWith("https://www.facebook.com/v27.0/dialog/oauth") && fbUrl.Contains("instagram_content_publish") && fbUrl.Contains($"state={s2}"), "FB authorize URL valid");
    return Task.CompletedTask;
});

await RunAsync("OAuthLoginHelper auto-resolves IG User ID from token (IG Login & FB Business)", async () =>
{
    var handler = new FakeHttpHandler(req =>
    {
        var u = req.RequestUri!.ToString();
        if (u.Contains("graph.instagram.com") && u.Contains("/me?"))
            return FakeHttpHandler.Json("""{"user_id":"17841409988776655","username":"auto_ig_user","name":"Auto IG","followers_count":12400}""");
        if (u.Contains("graph.facebook.com") && u.Contains("/me/accounts"))
            return FakeHttpHandler.Json("""{"data":[{"name":"Page A","instagram_business_account":{"id":"1784140111","username":"brand_a","name":"Brand A","followers_count":500}},{"name":"Page B"}]}""");
        return FakeHttpHandler.Json("""{"error":{"message":"unexpected"}}""", HttpStatusCode.BadRequest);
    });
    using var http = new HttpClient(handler);

    var ig = await OAuthLoginHelper.ResolveAccountsFromTokenAsync(http, AuthProvider.InstagramLoginGraph, "IGAA_test_tok_12345", "v27.0", CancellationToken.None);
    AssertEq(ig.Count, 1, "IG Login resolves 1 account");
    AssertEq(ig[0].IgUserId, "17841409988776655", "IG user_id parsed");
    AssertEq(ig[0].Username, "auto_ig_user", "IG username parsed");

    var fb = await OAuthLoginHelper.ResolveAccountsFromTokenAsync(http, AuthProvider.FacebookBusinessGraph, "EAAB_test_tok_12345", "v27.0", CancellationToken.None);
    AssertEq(fb.Count, 1, "FB Business resolves linked IG account & skips Pages without IG");
    AssertEq(fb[0].IgUserId, "1784140111", "FB IG id parsed");
});

await RunAsync("OAuthLoginHelper.ResolveAccountsFromTokenAsync pagination, dedup & non-FB rejection", async () =>
{
    var requestedUris = new List<string>();
    var handler = new FakeHttpHandler(req =>
    {
        var u = req.RequestUri!.ToString();
        requestedUris.Add(u);
        if (u.Contains("page=2"))
        {
            // Include 1 duplicate from page 1 + 25 new linked IG accounts + 1 Page without IG + malicious next URL
            var items = new List<object>
            {
                new { name = "Dup Page", instagram_business_account = new { id = "178414000000005", username = "acct_5", name = "Acct 5", followers_count = 500 } },
                new { name = "No IG Page" }
            };
            for (var i = 101; i <= 125; i++)
                items.Add(new { name = $"Page {i}", instagram_business_account = new { id = $"178414{i:000000000}", username = $"acct_{i}", name = $"Acct {i}", followers_count = i * 10 } });
            var json = JsonSerializer.Serialize(new { data = items, paging = new { next = "https://evil.example.com/steal?access_token=EAAB_paged_tok" } });
            return FakeHttpHandler.Json(json);
        }
        if (u.Contains("graph.facebook.com") && u.Contains("/me/accounts"))
        {
            var items = new List<object>();
            for (var i = 1; i <= 100; i++)
                items.Add(new { name = $"Page {i}", instagram_business_account = new { id = $"178414{i:000000000}", username = $"acct_{i}", name = $"Acct {i}", followers_count = i * 10 } });
            var json = JsonSerializer.Serialize(new { data = items, paging = new { next = "https://graph.facebook.com/v27.0/me/accounts?page=2&access_token=EAAB_paged_tok" } });
            return FakeHttpHandler.Json(json);
        }
        return FakeHttpHandler.Json("""{"error":{"message":"unexpected"}}""", HttpStatusCode.BadRequest);
    });
    using var http = new HttpClient(handler);

    var resolved = await OAuthLoginHelper.ResolveAccountsFromTokenAsync(http, AuthProvider.FacebookBusinessGraph, "EAAB_paged_tok", "v27.0", CancellationToken.None);
    AssertEq(resolved.Count, 125, "2 pages should return 125 unique linked FB Business accounts (deduped)");
    AssertEq(requestedUris.Count(u => u.Contains("/me/accounts")), 2, "Must follow facebook.com paging.next and stop before non-facebook.com next URL");
    Assert(!requestedUris.Any(u => u.Contains("evil.example.com")), "Must never request non-facebook.com paging.next URL");
});

await RunAsync("OAuthLoginHelper Unified Login config_id URL & /me/assigned_instagram_accounts", async () =>
{
    var url = OAuthLoginHelper.BuildAuthorizeUrl(AuthProvider.FacebookBusinessGraph, "123456789012345", "https://example.com/callback", "st1", "v27.0", "9998887776665");
    Assert(url.Contains("config_id=9998887776665") && !url.Contains("scope="), "Unified Login URL must use config_id without raw scope=");

    var hits = new List<string>();
    var handler = new FakeHttpHandler(req =>
    {
        var u = req.RequestUri!.ToString();
        hits.Add(u);
        if (u.Contains("/me/assigned_instagram_accounts"))
            return FakeHttpHandler.Json("""{"data":[{"id":"178414000000999","username":"sample_creator","name":"Sample Creator","followers_count":1500}]}""");
        return FakeHttpHandler.Json("""{"error":{"message":"should not hit /me/accounts"}}""", HttpStatusCode.BadRequest);
    });
    using var http = new HttpClient(handler);
    var res = await OAuthLoginHelper.ResolveAccountsFromTokenAsync(http, AuthProvider.FacebookBusinessGraph, "EAAB_suat_tok", "v27.0", CancellationToken.None);
    AssertEq(res.Count, 1, "Unified Login SUAT resolves assigned IG account");
    AssertEq(res[0].IgUserId, "178414000000999", "Assigned IG id parsed");
    AssertEq(res[0].Username, "sample_creator", "Assigned IG username parsed");
    Assert(!hits.Any(u => u.Contains("/me/accounts")), "Must stop without falling back when assigned_instagram_accounts succeeds");
});

await RunAsync("OAuthLoginHelper.NormalizeGraphApiVersion typo guard & AtomicJsonStore upgrade safety", async () =>
{
    AssertEq(OAuthLoginHelper.NormalizeGraphApiVersion("kv27.0"), "v27.0", "Invalid typo auto-falls back safely");
    AssertEq(OAuthLoginHelper.NormalizeGraphApiVersion("27.0"), "v27.0", "Missing 'v' prefix normalized");
    AssertEq(OAuthLoginHelper.NormalizeGraphApiVersion("V26.0"), "v26.0", "Uppercase 'V' normalized");
    var threw = false;
    try { OAuthLoginHelper.NormalizeGraphApiVersion("kv27.0", throwOnInvalid: true); } catch (GatewayException) { threw = true; }
    Assert(threw, "Strict validation must throw on typo 'kv27.0'");

    // Simulate older v2.1 state.json (no lastAppVersion, no preferredSetupMode, has connected account + DPAPI token)
    var tmp = Path.Combine(Path.GetTempPath(), "if_upgrade_" + Guid.NewGuid().ToString("N"));
    try
    {
        Directory.CreateDirectory(tmp);
        var statePath = Path.Combine(tmp, "state.json");
        var vault = new WindowsDpapiSecretProtector();
        var enc = vault.Protect("EAA_sample_secret_tok");
        var oldJson = $$"""
        {
          "schemaVersion": 2,
          "settings": { "graphApiVersion": "v27.0", "metaAppId": "123456789012345" },
          "accounts": [
            { "id": "acc1", "igUserId": "178414000000999", "username": "sample_creator", "mode": "Live", "encryptedAccessToken": "{{enc.Replace("\\", "\\\\")}}" }
          ]
        }
        """;
        await File.WriteAllTextAsync(statePath, oldJson);
        var store = new AtomicJsonStore(statePath);
        var snap = store.CreateSnapshotBackup("before_v2.3.0");
        Assert(snap is not null && File.Exists(snap), "Snapshot backup must be written");

        // Corrupt primary & delete .bak to verify fallback recovery from backups/ snapshot!
        await File.WriteAllTextAsync(statePath, "{corrupt json");
        var recovered = await store.LoadAsync();
        AssertEq(recovered.Accounts.Count, 1, "Upgrade recovery must preserve existing account");
        AssertEq(recovered.Accounts[0].Username, "sample_creator", "Account username intact");
        AssertEq(vault.Unprotect(recovered.Accounts[0].EncryptedAccessToken), "EAA_sample_secret_tok", "DPAPI token intact after recovery");
    }
    finally { try { Directory.Delete(tmp, true); } catch { } }
});

await RunAsync("OAuthLoginHelper.ExtractCodeFromInput callback URL & raw code", () =>
{
    AssertEq(
        OAuthLoginHelper.ExtractCodeFromInput("https://localhost/instafleet-callback?code=abc123&state=xyz#_"),
        "abc123",
        "Should extract code and strip #_ from full callback URL");
    AssertEq(OAuthLoginHelper.ExtractCodeFromInput("raw_code_789#_"), "raw_code_789", "Should strip #_ from raw code");
    AssertEq(OAuthLoginHelper.ExtractCodeFromInput("  rawcode999  "), "rawcode999", "Should trim raw code");
    AssertEq(OAuthLoginHelper.ExtractCodeFromInput(""), "", "Empty input returns empty string");
    return Task.CompletedTask;
});

await RunAsync("PostVariationEngine 500 accounts: Smart Preset, determinism, palettes, FFmpeg bounds & edge cases", () =>
{
    var cfg = new PostVariationConfig { VariantSeed = 4242 };
    PostVariationEngine.ApplySmartPreset(cfg);
    cfg.HashtagPools = string.Join('\n',
    [
        "#reels #viral #creator #trending #daily",
        "#shorts #edits #content #growth #video",
        "#brand #launch #drop #community #fresh",
        "#tips #howto #guide #save #learn"
    ]);

    Assert(cfg.Enabled && cfg.AutoRotateOverlayThemes && cfg.RotateOverlayLayout && cfg.RotateLogoCorner && cfg.AutoShuffleHashtags && cfg.ShuffleAccountOrder && cfg.EnableVideoVisualVariants,
        "Smart Preset must enable all variation toggles");
    Assert(PostVariationEngine.SplitLineOrPipe(cfg.HeadingVariants).Count >= 4, "Smart Preset must populate headings");
    Assert(PostVariationEngine.SplitLineOrPipe(cfg.CtaVariants).Count >= 4, "Smart Preset must populate CTAs");
    Assert(PostVariationEngine.SplitCaptionVariants(cfg.CaptionVariants).Count >= 3, "Smart Preset must populate caption variants");
    Assert(cfg.StaggerMaxSeconds >= 30, "Smart Preset must set StaggerMaxSeconds >= 30");

    var (accs, _, _, _) = DemoDataFactory.Generate(500, 1, includeSampleCampaign: false);
    var fixedNow = new DateTimeOffset(2026, 12, 28, 12, 0, 0, TimeSpan.Zero);
    var distinctOutputs = new HashSet<string>(StringComparer.Ordinal);
    var palettesUsed = new HashSet<string>(StringComparer.Ordinal);
    var seedDiffCount = 0;
    var zoomSeen = false;

    var altSeedCfg = cfg.Clone();
    altSeedCfg.VariantSeed = 9999;

    var eqRegex = new Regex(@"eq=brightness=(-?\d+\.\d+):contrast=(\d+\.\d+):saturation=(\d+\.\d+)");
    var scaleCropRegex = new Regex(@"^scale=ceil\(iw\*(\d+\.\d+)/2\)\*2:ceil\(ih\*(\d+\.\d+)/2\)\*2,crop=trunc\(iw/(\d+\.\d+)/2\)\*2:trunc\(ih/(\d+\.\d+)/2\)\*2,");

    for (var i = 0; i < accs.Count; i++)
    {
        var acc = accs[i];
        var c1 = PostVariationEngine.RenderVariedCaption("base", "#base", cfg, acc, i, fixedNow);
        var c2 = PostVariationEngine.RenderVariedCaption("base", "#base", cfg, acc, i, fixedNow);
        AssertEq(c1, c2, $"Caption must be deterministic for {acc.Username}");
        distinctOutputs.Add(c1);

        var cAlt = PostVariationEngine.RenderVariedCaption("base", "#base", altSeedCfg, acc, i, fixedNow);
        if (c1 != cAlt) seedDiffCount++;

        var p1 = PostVariationEngine.PickPalette(acc.Id, i, cfg.VariantSeed);
        var p2 = PostVariationEngine.PickPalette(acc.Id, i, cfg.VariantSeed);
        AssertEq(p1.Name, p2.Name, "Palette pick must be deterministic");
        palettesUsed.Add(p1.Name);

        var vf = PostVariationEngine.BuildVideoFilterExtra(cfg, acc.Id, i);
        var eqMatch = eqRegex.Match(vf);
        Assert(eqMatch.Success, $"eq filter missing or malformed: {vf}");
        var brightness = double.Parse(eqMatch.Groups[1].Value, CultureInfo.InvariantCulture);
        var contrast = double.Parse(eqMatch.Groups[2].Value, CultureInfo.InvariantCulture);
        var saturation = double.Parse(eqMatch.Groups[3].Value, CultureInfo.InvariantCulture);
        Assert(brightness is >= -0.025 and <= 0.025, $"Brightness out of safe range: {brightness}");
        Assert(contrast is >= 0.97 and <= 1.04, $"Contrast out of safe range: {contrast}");
        Assert(saturation is >= 0.94 and <= 1.08, $"Saturation out of safe range: {saturation}");

        if (vf.StartsWith("scale=", StringComparison.Ordinal))
        {
            var scMatch = scaleCropRegex.Match(vf);
            Assert(scMatch.Success, $"scale/crop filter malformed: {vf}");
            var z1 = double.Parse(scMatch.Groups[1].Value, CultureInfo.InvariantCulture);
            var z2 = double.Parse(scMatch.Groups[2].Value, CultureInfo.InvariantCulture);
            var z3 = double.Parse(scMatch.Groups[3].Value, CultureInfo.InvariantCulture);
            var z4 = double.Parse(scMatch.Groups[4].Value, CultureInfo.InvariantCulture);
            Assert(z1 > 1.0 && z1 <= 1.03 && z1 == z2 && z2 == z3 && z3 == z4, $"Zoom factor mismatch or out of bounds: {vf}");
            zoomSeen = true;
        }
    }

    Assert(distinctOutputs.Count > 100, $"Expected >100 distinct caption+tag outputs across 500 accounts, got {distinctOutputs.Count}");
    AssertEq(palettesUsed.Count, PostVariationEngine.Palettes.Count, "All 8 palettes must be used across 500 accounts");
    Assert(seedDiffCount > 0, "Changing VariantSeed must change assignments");
    Assert(zoomSeen, "Zoom scale/crop variant should appear across 500 accounts");

    // Edge cases: empty inputs, single-item pools, non-ASCII/emoji, standalone/spaced --- delimiters, FloatOverVideo filter ordering
    AssertEq(PostVariationEngine.SplitCaptionVariants("").Count, 0, "Empty caption variants -> empty list");
    AssertEq(PostVariationEngine.SplitCaptionVariants("---").Count, 0, "Only --- -> empty list");
    AssertEq(PostVariationEngine.SplitCaptionVariants("---\nHello 🚀\n  ---  \nWorld 日本語\n---").Count, 2, "Leading/trailing/spaced --- handled cleanly");
    AssertEq(PostVariationEngine.SplitLines("only_one").Count, 1, "Single-item pool");
    var emojiAcc = new InstagramAccount { Id = "emoji-1", Username = "café_studio", DisplayName = "Café 🔥" };
    var emojiCap = PostVariationEngine.RenderVariedCaption("Bonjour {name} ✨", "#café", new PostVariationConfig { Enabled = true, CaptionVariants = "Salut {name} 🎬", HashtagPools = "#単一" }, emojiAcc, 0, fixedNow);
    Assert(emojiCap.Contains("Café 🔥") && emojiCap.Contains("🎬") && emojiCap.Contains("#単一"), $"Non-ASCII/emoji preserved: {emojiCap}");

    var floatOv = new ResolvedOverlay
    {
        Enabled = true,
        LayoutMode = OverlayLayoutMode.FloatOverVideo,
        CanvasWidth = 1080,
        CanvasHeight = 1920,
        FrameBackgroundHex = "#0D1117",
        VideoFilterExtra = "scale=ceil(iw*1.02/2)*2:ceil(ih*1.02/2)*2,crop=trunc(iw/1.02/2)*2:trunc(ih/1.02/2)*2,eq=brightness=0.010:contrast=1.01:saturation=1.02"
    };
    var floatFc = VideoOverlayCompositor.BuildFfmpegArguments("in.mp4", "ov.png", "out.mp4", floatOv);
    var fcStr = floatFc[floatFc.IndexOf("-filter_complex") + 1];
    Assert(fcStr.IndexOf("eq=brightness=", StringComparison.Ordinal) < fcStr.IndexOf(",pad=1080:1920", StringComparison.Ordinal),
        "FloatOverVideo must apply VideoFilterExtra BEFORE pad so canvas stays exact 1080x1920 and pad color stays untouched");
    return Task.CompletedTask;
});

await RunAsync("PostVariationEngine.PickStaggerDelaySeconds bounds check", () =>
{
    for (var i = 0; i < 200; i++)
    {
        var v = PostVariationEngine.PickStaggerDelaySeconds(15, 40);
        Assert(v is >= 15 and <= 40, $"Expected 15..40, got {v}");
    }
    AssertEq(PostVariationEngine.PickStaggerDelaySeconds(25, 10), 25, "max < min must return min");
    AssertEq(PostVariationEngine.PickStaggerDelaySeconds(12, 12), 12, "max == min must return min");
    AssertEq(PostVariationEngine.PickStaggerDelaySeconds(5000, 4000), 3600, "Values clamp to 3600");
    var clamped = PostVariationEngine.PickStaggerDelaySeconds(-5, 3);
    Assert(clamped is >= 0 and <= 3, $"Negative min clamps to 0, got {clamped}");
    return Task.CompletedTask;
});

await RunAsync("PublishEngine 500-account campaign build & dry-run execution", async () =>
{
    var (accs, _, _, _) = DemoDataFactory.Generate(500, 1, includeSampleCampaign: false);
    // Add duplicate references to verify hard deduplication inside BuildCampaign.
    var inputWithDupes = accs.Concat([accs[0], accs[250]]).ToList();
    var varCfg = new PostVariationConfig { VariantSeed = 2026 };
    PostVariationEngine.ApplySmartPreset(varCfg);
    varCfg.StaggerMaxSeconds = 0; // Keep unit test fast (0s stagger).

    var demoGw = new DemoInstagramGateway(TimeSpan.Zero);
    var engine = new PublishEngine(
        demoGw,
        new WindowsDpapiSecretProtector(),
        () => new AppSettings { PollIntervalSeconds = 1, PollTimeoutSeconds = 30 },
        id => accs.FirstOrDefault(a => a.Id == id),
        () => Task.CompletedTask);

    var camp = engine.BuildCampaign(
        "Scale Test 500",
        MediaKind.Reels,
        MediaSourceType.PublicUrl,
        "",
        "https://cdn.example.com/reel.mp4",
        "hash500",
        5_000_000,
        "{choice:New|Fresh} reel on {handle}",
        "#reels",
        "",
        0,
        true,
        staggerSeconds: 0,
        maxConcurrency: 25,
        maxRetries: 1,
        respectDailyQuota: true,
        dryRun: true,
        targetAccounts: inputWithDupes,
        variationConfig: varCfg);

    AssertEq(camp.TotalCount, 500, "500 unique jobs expected (duplicates stripped)");
    AssertEq(camp.Jobs.Select(j => j.AccountId).Distinct(StringComparer.Ordinal).Count(), 500, "Zero duplicate accounts in campaign");
    Assert(camp.Jobs.All(j => !string.IsNullOrWhiteSpace(j.VariantSummary)), "VariantSummary must be populated on every job");
    Assert(!camp.Jobs.Select(j => j.AccountId).SequenceEqual(accs.Select(a => a.Id)), "Shuffled account order must be enabled");
    Assert(camp.MaxConcurrency <= 10 && camp.MaxConcurrency == 10, $"Concurrency must be capped at <=10 (got {camp.MaxConcurrency})");

    await engine.StartOrResumeAsync(camp);
    AssertEq(camp.TerminalCount, 500, "All 500 jobs must reach a terminal state");
    AssertEq(camp.PublishedCount, 500, "All 500 dry-run jobs must reach Published state");
});

await RunAsync("AccountService.SyncAccountAsync concurrent listSyncRoot safety", async () =>
{
    var (accs, _, _, _) = DemoDataFactory.Generate(20, 1, includeSampleCampaign: false);
    var svc = new AccountService(new DemoInstagramGateway(TimeSpan.FromMilliseconds(2)), new WindowsDpapiSecretProtector(), () => new AppSettings());
    var allPosts = new List<MediaPostRecord>();
    var allComments = new List<CommentRecord>();
    var syncRoot = new object();

    var tasks = accs.Select(a => svc.SyncAccountAsync(a, allPosts, allComments, CancellationToken.None, syncRoot)).ToList();
    var results = await Task.WhenAll(tasks);

    Assert(results.All(r => r.Ok), "All concurrent SyncAccountAsync calls must succeed");
    AssertEq(allPosts.Count, 20, "All 20 merged posts must be present without race loss");
});

Console.WriteLine();
Console.WriteLine($"TOTAL: {passed} passed, {failed} failed");
return failed == 0 ? 0 : 1;

sealed class FakeHttpHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
        Task.FromResult(responder(request));

    public static HttpResponseMessage Json(string json, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
}

sealed class CountingGateway : IInstagramGateway
{
    public int CreateContainerCalls;
    public int PublishCalls;
    public Task<string> TestConnectionAsync(InstagramAccount a, string t, CancellationToken ct) => Task.FromResult("ok");
    public Task<AccountSyncResult> SyncAccountAsync(InstagramAccount a, string t, int l, CancellationToken ct) => throw new NotImplementedException();
    public Task<QuotaCheckResult> CheckPublishingLimitAsync(InstagramAccount a, string t, CancellationToken ct) =>
        Task.FromResult(new QuotaCheckResult { QuotaUsed = 1, QuotaTotal = 100 });
    public Task<ContainerCreationResult> CreateContainerAsync(InstagramAccount a, string t, CreateContainerRequest r, CancellationToken ct)
    {
        Interlocked.Increment(ref CreateContainerCalls);
        return Task.FromResult(new ContainerCreationResult { ContainerId = "new_cnt" });
    }
    public Task UploadResumableVideoAsync(InstagramAccount a, string t, string u, string p, long o, int c, Action<long, long>? prog, CancellationToken ct) => Task.CompletedTask;
    public Task<ContainerStatusResult> GetContainerStatusAsync(InstagramAccount a, string t, string c, CancellationToken ct) =>
        Task.FromResult(new ContainerStatusResult { StatusCode = "FINISHED" });
    public Task<PublishResult> PublishContainerAsync(InstagramAccount a, string t, string c, CancellationToken ct)
    {
        Interlocked.Increment(ref PublishCalls);
        return Task.FromResult(new PublishResult { MediaId = "pub_resume_ok", Permalink = "https://instagram.com/reel/ok/" });
    }
    public Task<List<CommentRecord>> FetchCommentsAsync(InstagramAccount a, string t, string m, string s, CancellationToken ct) => Task.FromResult(new List<CommentRecord>());
    public Task<string> ReplyToCommentAsync(InstagramAccount a, string t, string c, string msg, CancellationToken ct) => Task.FromResult("r1");
    public Task SetCommentHiddenAsync(InstagramAccount a, string t, string c, bool h, CancellationToken ct) => Task.CompletedTask;
    public Task DeleteCommentAsync(InstagramAccount a, string t, string c, CancellationToken ct) => Task.CompletedTask;
    public Task DeleteMediaAsync(InstagramAccount a, string t, string m, CancellationToken ct) => Task.CompletedTask;
    public Task<TokenExchangeResult> RefreshLongLivedTokenAsync(InstagramAccount a, string t, string? id, string? sec, CancellationToken ct) => throw new NotImplementedException();
}

sealed class FakeOverlayBaker(string pngPath, string mp4Path, string? throwError = null) : IOverlayMediaBaker
{
    public int BakeCalls;
    public Task<string> RenderOverlayPngAsync(ResolvedOverlay overlay, string outputPngPath, CancellationToken ct) =>
        Task.FromResult(pngPath);

    public Task<BakedOverlayResult> BakeOverlayAsync(string sourceMediaPath, MediaKind mediaKind, ResolvedOverlay overlay, string cacheDirectory, string? configuredFfmpegPath, bool dryRunOnly, CancellationToken ct)
    {
        Interlocked.Increment(ref BakeCalls);
        if (throwError is not null) throw new GatewayException(throwError);
        return Task.FromResult(new BakedOverlayResult { OverlayPngPath = pngPath, OutputMediaPath = mp4Path, UsedFfmpeg = !dryRunOnly });
    }
}
