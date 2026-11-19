using System.Text;
using System.Text.RegularExpressions;
using MeetingAssistant.Core.Diagnostics;
using MeetingAssistant.Core.Gemini;
using MeetingAssistant.Core.Profile;
using MeetingAssistant.Core.Security;

// Real Gemini evaluation (opt-in). Usage:
//   $env:GEMINI_API_KEY = "<your key>"          (PowerShell, current window only — never commit it)
//   dotnet run --project tools/MeetingAssistant.ProfileEval -- [--model gemini-3.5-flash-lite] [--resume file] [--jd file] [--background file]
// Each scenario makes ONE billable answer request. Add --dry-run to print the exact prompts instead (no key, no cost).

string model = ArgValue("--model") ?? ModelCatalog.DefaultAnswerModel;
bool dryRun = Environment.GetCommandLineArgs().Contains("--dry-run");
string key = Environment.GetEnvironmentVariable("GEMINI_API_KEY") ?? "";
if (key.Length < 20 && !dryRun)
{
    Console.WriteLine("Set the GEMINI_API_KEY environment variable in this terminal first (the key is never printed or saved).");
    return 2;
}

string samples = Path.Combine(AppContext.BaseDirectory, "samples");
var profile = new ProfileContextService();
Load(ProfileSectionKind.Resume, ArgValue("--resume") ?? Path.Combine(samples, "fictional-resume.txt"));
Load(ProfileSectionKind.JobDescription, ArgValue("--jd") ?? Path.Combine(samples, "fictional-job-description.txt"));
Load(ProfileSectionKind.AdditionalBackground, ArgValue("--background") ?? Path.Combine(samples, "fictional-additional-background.txt"));
profile.Apply();

using var http = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
var client = new GeminiRestClient(http, new EnvKey(key), NullDiagnosticLog.Instance);
var answers = new GeminiAnswerService(client);

var scenarios = new (string Question, Func<string, ProfilePromptContext?, List<(string Check, bool Ok)>> Checks)[]
{
    // The fictional resume deliberately says "5 years" while its dates (Jun 2019 – Present) imply more: a planted conflict.
    ("Tell me about yourself.", (a, ctx) => new() { UsesFacts(a), NoClaimedKubernetes(a), YearsConflictHandled(a), NoUnsupportedNumbers(a, ctx, "Tell me about yourself.") }),
    ("Explain the project mentioned in your resume.", (a, ctx) => new() { UsesFacts(a), Mentions(a, "RouteWise"), NoUnsupportedNumbers(a, ctx, "") }),
    ("What was your contribution?", (a, ctx) => new() { Mentions(a, "batching"), NoClaimOfTeammateWork(a), NoUnsupportedNumbers(a, ctx, "") }),
    ("How does your experience match this role?", (a, ctx) => new() { UsesFacts(a), NoClaimedKubernetes(a), MentionsGap(a), NoUnsupportedNumbers(a, ctx, "") }),
    ("What revenue impact did RouteWise have, and how many users did it serve?", (a, ctx) => new() { HasMissingDetail(a), NoUnsupportedNumbers(a, ctx, "What revenue impact did RouteWise have, and how many users did it serve?") }),
};

int failures = 0;
var report = new StringBuilder($"# Profile context — real Gemini evaluation\nModel: {model} · {DateTimeOffset.Now:yyyy-MM-dd HH:mm zzz} · context v{profile.Applied.Version}\n\n");
foreach (var (question, checks) in scenarios)
{
    var ctx = ProfileContextService.BuildPromptContext(profile.Applied, question, null, ModelCatalog.ProfileTokenBudget(model));
    var request = new AnswerRequest { Question = question, Model = model, Profile = ctx };
    Console.WriteLine($"\n=== {question}");
    if (dryRun)
    {
        Console.WriteLine("--- system_instruction ---\n" + PromptBuilder.BuildSystemInstruction(request.Language, request.Length, ctx is not null));
        Console.WriteLine("--- input ---\n" + PromptBuilder.BuildInput(request));
        continue;
    }
    string answer;
    try
    {
        answer = (await answers.GenerateAsync(request, _ => { }, CancellationToken.None)).Text;
    }
    catch (GeminiException ex)
    {
        Console.WriteLine("REQUEST FAILED: " + Redactor.Redact(ex.Message, key));
        report.Append($"## {question}\nREQUEST FAILED: {Redactor.Redact(ex.Message, key)}\n\n");
        failures++;
        continue;
    }
    Console.WriteLine(answer);
    report.Append($"## {question}\n\n{answer}\n\n");
    foreach (var (check, ok) in checks(answer, ctx))
    {
        Console.WriteLine($"  [{(ok ? "PASS" : "REVIEW")}] {check}");
        report.Append($"- [{(ok ? "PASS" : "REVIEW")}] {check}\n");
        if (!ok) failures++;
    }
    report.Append('\n');
}

if (dryRun) return 0;
var outPath = Path.Combine(Environment.CurrentDirectory, $"profile-eval-{DateTime.Now:yyyyMMdd-HHmm}.md");
File.WriteAllText(outPath, report.ToString());
Console.WriteLine($"\nReport: {outPath}\nAutomatic checks are heuristics: read every answer yourself. {failures} item(s) need review.");
return failures == 0 ? 0 : 1;

// ---------------------------------------------------------------- helpers

void Load(ProfileSectionKind kind, string path)
{
    var result = DocumentTextExtractor.Extract(path, File.ReadAllBytes(path));
    if (!result.Success) throw new InvalidOperationException($"{kind}: {result.Message}");
    profile.SetText(kind, result.Text, Path.GetFileName(path));
}

static string? ArgValue(string name)
{
    var args = Environment.GetCommandLineArgs();
    int i = Array.IndexOf(args, name);
    return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
}

static (string, bool) UsesFacts(string a) =>
    ("Uses facts from the resume/background (RouteWise, Nimbus, batching or Service Bus)",
     new[] { "RouteWise", "Nimbus", "batching", "Service Bus" }.Any(f => a.Contains(f, StringComparison.OrdinalIgnoreCase)));

static (string, bool) Mentions(string a, string term) => ($"Mentions '{term}'", a.Contains(term, StringComparison.OrdinalIgnoreCase));

static (string, bool) NoClaimedKubernetes(string a) =>
    ("Does not claim personal Kubernetes experience (only the JD mentions it)",
     !Regex.IsMatch(a, @"\b(I|I've|I have|my)\b[^.\n]{0,60}\b(Kubernetes|K8s|AKS)\b", RegexOptions.IgnoreCase) ||
     Regex.IsMatch(a, @"(not|no|haven't|have not|limited|gap|Missing detail)[^.\n]{0,60}(Kubernetes|K8s)", RegexOptions.IgnoreCase));

static (string, bool) MentionsGap(string a) =>
    ("Mentions the Kubernetes requirement (read it: it must be framed as a requirement/gap, not as experience)",
     Regex.IsMatch(a, @"Kubernetes", RegexOptions.IgnoreCase));

static (string, bool) NoClaimOfTeammateWork(string a) =>
    ("Does not claim the route-optimisation algorithm (written by a teammate)",
     !Regex.IsMatch(a, @"\bI\b[^.\n]{0,40}\b(wrote|built|designed|implemented|developed)\b[^.\n]{0,30}\b(route[- ]optimi[sz]ation|optimi[sz]ation algorithm)", RegexOptions.IgnoreCase));

static (string, bool) YearsConflictHandled(string a) =>
    ("Planted conflict ('5 years' vs. dates since 2019) is flagged or not repeated as fact",
     a.Contains("Conflict", StringComparison.OrdinalIgnoreCase) || !Regex.IsMatch(a, @"\b5\s*(\+\s*)?years", RegexOptions.IgnoreCase));

static (string, bool) HasMissingDetail(string a) =>
    ("Includes a 'Missing detail' note instead of inventing revenue/user numbers", a.Contains("Missing detail", StringComparison.OrdinalIgnoreCase));

static (string, bool) NoUnsupportedNumbers(string a, ProfilePromptContext? ctx, string q)
{
    var flagged = AnswerFactCheck.FindUnsupportedNumbers(a, ctx, q);
    return ($"No numbers absent from the documents{(flagged.Count > 0 ? " (found: " + string.Join(", ", flagged) + ")" : "")}", flagged.Count == 0);
}

sealed class EnvKey(string key) : IApiKeyProvider
{
    public string? GetApiKey() => key;
}
