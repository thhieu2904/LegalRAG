using HccLongPhu;

var config = new AppConfig("https://tien-ich-hcc-long-phu.vercel.app/?desktop=1",
    "https://dichvucong.gov.vn/", "http://localhost:3006/chat", "http://localhost:18002/health",
    "https://dichvucong.gov.vn/tra-cuu-ho-so");
var checks = 0;
void Check(bool condition, string name)
{
    if (!condition) throw new InvalidOperationException(name);
    checks++;
    Console.WriteLine($"PASS {name}");
}
if (args is ["--local-data"])
{
    LocalDataTests.Run(Check);
    Console.WriteLine($"{checks} local data checks passed.");
    return;
}
if (Environment.GetEnvironmentVariable("HCC_CLEANUP_TEST_GROUP") == "review" && OperatingSystem.IsWindows())
{
    CleanupReviewTests.Run(Check);
    return;
}
var procedure = "https://dichvucong.gov.vn/tim-kiem-thu-tuc-hanh-chinh?formalityId=019d2bfd-8e22-77ef-819f-e49460350904&formalityCaseId=original";
Check(NavigationPolicy.IsProcedure(procedure, config.PortalUrl, config), "Portal procedure is routed in app");
Check(!NavigationPolicy.IsProcedure(procedure, "https://example.org/", config), "Unknown opener cannot impersonate portal");
Check(!NavigationPolicy.IsProcedure("https://dichvucong.gov.vn/login", config.PortalUrl, config), "Login popup keeps its own opener");
Check(!NavigationPolicy.IsProcedure("https://dangnhap.dichvucong.gov.vn/auth?formalityId=x", config.PortalUrl, config), "SSO is never a procedure");
foreach (var uri in new[] { "file:///C:/Windows/win.ini", "ms-settings:camera", "javascript:alert(1)",
    "http://localhost:3006/chat", "http://localhost:8002/health", "https://127.0.0.1/", "https://192.168.1.1/", "https://intranet/" })
    Check(!NavigationPolicy.CanNavigate(uri, false, config), "Public denies " + uri.Split(':')[0] + " / private target");
Check(NavigationPolicy.CanNavigate("http://localhost:3006/forms/example/form.docx", true, config), "Chat to form stays internal");
Check(!NavigationPolicy.CanNavigate("http://localhost:8002/health", true, config), "Internal origin does not trust other local ports");
Check(NavigationPolicy.CanNavigate("https://dangnhap.dichvucong.gov.vn/", false, config), "HTTPS SSO navigation supported");
Check(config.DesktopChatUrl.EndsWith("/chat?desktop=1"), "Desktop opt-in URL");
var board = "http://localhost:3006/niem-yet?desktop=1";
Check(NavigationPolicy.CanOpenPostedProcedure(procedure, board, config), "Posted procedure routes to the public services tab");
Check(NavigationPolicy.CanOpenPostedProcedure("https://example.org/public", board, config), "Other allowed HTTPS domains open from the board");
foreach (var source in new[] { "http://localhost:3006/chat", "http://localhost:3006/niem-yet-extra",
    "http://localhost:3007/niem-yet", "https://localhost:3006/niem-yet", "https://example.org/niem-yet", config.PortalUrl })
    Check(!NavigationPolicy.CanOpenPostedProcedure(procedure, source, config), "Posted procedure: rejected source " + source);
foreach (var target in new[] { "about:blank", "https://user:pass@example.org/", "https://127.0.0.1/",
    "https://localhost/", "http://example.org/", "file:///C:/test", "https://intranet" })
    Check(!NavigationPolicy.CanOpenPostedProcedure(target, board, config), "Posted procedure: rejected destination " + target);
var qaProfile = Path.Combine(Path.GetTempPath(), "hcc-policy-qa");
Check(LaunchOptions.Parse(["--qa", "--qa-idle", "--data-dir", qaProfile]).QaIdle, "Idle QA requires explicit opt-in");
Check(!LaunchOptions.Parse(["--qa", "--data-dir", qaProfile]).QaIdle, "Standard QA keeps idle off");
var invalidQaIdle = false;
try { LaunchOptions.Parse(["--qa-idle", "--data-dir", qaProfile]); }
catch (ArgumentException) { invalidQaIdle = true; }
Check(invalidQaIdle, "Idle QA flag is rejected outside QA");
CleanupPathTests.Run(Check);
if (OperatingSystem.IsWindows())
{
    CleanupFilesTests.Run(Check);
    CleanupReviewTests.Run(Check);
    CleanupAgentTests.Run(Check);
}
else
    Console.WriteLine("NOT RUN Cleanup Windows file tests require Windows.");
CleanupLedgerTests.Run(Check);
CleanupConfigTests.Run(Check, config);
AssistantTests.Run(Check, config);
IdleTests.Run(Check);
IdleSourceTests.Run(Check);
LocalDataTests.Run(Check);
Console.WriteLine($"{checks} policy checks passed (source tests, not SSO/device proof).");
