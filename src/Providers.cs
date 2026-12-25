using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;

namespace TaskbarUsage
{
    /// <summary>A saved login, read only. This app never renews or writes logins.</summary>
    public sealed class Login
    {
        public string Token;
        public string AccountId;
        public string Problem;
        /// <summary>No login at all, so this app is probably not in use here.</summary>
        public bool Missing;

        public static bool HideWhenMissing(bool missing, bool otherShown, bool otherMissing)
        {
            return missing && otherShown && !otherMissing;
        }

        public static Login Claude(string json, DateTime nowUtc)
        {
            var o = Json.Child(Json.Object(json), "claudeAiOauth");
            string token = Json.Get(o, "accessToken") as string;
            if (string.IsNullOrEmpty(token)) return new Login { Missing = true, Problem = "Not signed in. Sign in to Claude Code." };
            double expires = Json.Number(Json.Get(o, "expiresAt"));
            if (expires > 0 && Parse.Epoch.AddMilliseconds(expires) <= nowUtc)
                return new Login { Problem = "Login expired. Use Claude Code once to renew it." };
            return new Login { Token = token };
        }

        public static Login Codex(string json)
        {
            var o = Json.Child(Json.Object(json), "tokens");
            string token = Json.Get(o, "access_token") as string;
            if (string.IsNullOrEmpty(token)) return new Login { Missing = true, Problem = "Not signed in. Sign in to the Codex app." };
            return new Login { Token = token, AccountId = Json.Get(o, "account_id") as string };
        }
    }

    public static class Backoff
    {
        static readonly int[] Minutes = { 5, 10, 20, 30 };

        public static TimeSpan Next(int failures, TimeSpan? retryAfter)
        {
            TimeSpan wait = TimeSpan.FromMinutes(Minutes[Math.Max(0, Math.Min(Minutes.Length, failures) - 1)]);
            return retryAfter != null && retryAfter.Value > wait ? retryAfter.Value : wait;
        }
    }

    /// <summary>One account: its latest limits and when to ask again. Fetch runs off the UI thread, one at a time.</summary>
    public sealed class Provider
    {
        static readonly TimeSpan Every = TimeSpan.FromMinutes(3);
        static readonly TimeSpan MinGap = TimeSpan.FromMinutes(1);
        static readonly HttpClient Http = MakeClient();

        public readonly string Name;
        readonly bool claude;
        readonly object gate = new object();
        bool busy;
        int rateLimited;
        DateTime nextUtc = DateTime.MinValue, blockedUntilUtc = DateTime.MinValue, lastTryUtc = DateTime.MinValue;

        public volatile Limits Limits;
        public volatile string Error;
        public volatile bool Missing;
        long updatedTicks;

        public Provider(string name, bool isClaude) { Name = name; claude = isClaude; }

        public DateTime? UpdatedUtc
        {
            get { long t = System.Threading.Interlocked.Read(ref updatedTicks); return t == 0 ? (DateTime?)null : new DateTime(t, DateTimeKind.Utc); }
        }

        /// <summary>True when the numbers should be shown dimmed.</summary>
        public bool IsStale(DateTime nowUtc)
        {
            return UpdatedUtc == null || nowUtc - UpdatedUtc.Value > TimeSpan.FromMinutes(12);
        }

        static HttpClient MakeClient()
        {
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
            // No redirects: the login must never follow one to another address.
            return new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false }) { Timeout = TimeSpan.FromSeconds(15) };
        }

        public async Task<bool> FetchIfDue(DateTime nowUtc, bool force)
        {
            lock (gate)
            {
                if (busy || nowUtc < blockedUntilUtc) return false;
                bool passed = Passed(nowUtc) && nowUtc - lastTryUtc >= MinGap;
                if (force ? nowUtc - lastTryUtc < MinGap : nowUtc < nextUtc && !passed) return false;
                busy = true;
                lastTryUtc = nowUtc;
                nextUtc = nowUtc + Every;
            }
            try { await Fetch().ConfigureAwait(false); }
            catch (HttpRequestException) { Error = "No connection."; }
            catch (TaskCanceledException) { Error = "No answer from the server."; }
            catch (FileNotFoundException) { Missing = true; Error = SignIn(); }
            catch (DirectoryNotFoundException) { Missing = true; Error = SignIn(); }
            catch (IOException) { Error = "Could not read the saved login."; }
            catch (Exception) { Error = "Unexpected reply. The service may have changed."; }
            finally { lock (gate) busy = false; }
            return true;
        }

        bool Passed(DateTime nowUtc)
        {
            Limits l = Limits;
            return l != null && (Before(l.FiveHour, nowUtc) || Before(l.Weekly, nowUtc));
        }

        static bool Before(Limit l, DateTime nowUtc) { return l != null && l.ResetUtc != null && l.ResetUtc.Value <= nowUtc; }

        string SignIn() { return claude ? "Not signed in. Sign in to Claude Code." : "Not signed in. Sign in to the Codex app."; }

        async Task Fetch()
        {
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            string path = claude
                ? Path.Combine(Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR") ?? Path.Combine(home, ".claude"), ".credentials.json")
                : Path.Combine(Environment.GetEnvironmentVariable("CODEX_HOME") ?? Path.Combine(home, ".codex"), "auth.json");
            string text;
            using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var reader = new StreamReader(file))
                text = reader.ReadToEnd();
            Login login = claude ? Login.Claude(text, DateTime.UtcNow) : Login.Codex(text);
            Missing = login.Missing;
            if (login.Problem != null) { Error = login.Problem; return; }

            var request = new HttpRequestMessage(HttpMethod.Get, claude
                ? "https://api.anthropic.com/api/oauth/usage"
                : "https://chatgpt.com/backend-api/wham/usage");
            request.Headers.TryAddWithoutValidation("Authorization", "Bearer " + login.Token);
            request.Headers.TryAddWithoutValidation("User-Agent", "taskbar-usage-ai/1.0");
            request.Headers.TryAddWithoutValidation("Accept", "application/json");
            if (claude) request.Headers.TryAddWithoutValidation("anthropic-beta", "oauth-2025-04-20");
            else if (!string.IsNullOrEmpty(login.AccountId)) request.Headers.TryAddWithoutValidation("ChatGPT-Account-Id", login.AccountId);

            using (request)
            using (HttpResponseMessage reply = await Http.SendAsync(request).ConfigureAwait(false))
            {
                int code = (int)reply.StatusCode;
                if (code == 429)
                {
                    TimeSpan? wait = null;
                    if (reply.Headers.RetryAfter != null)
                        wait = reply.Headers.RetryAfter.Delta ?? (reply.Headers.RetryAfter.Date - DateTimeOffset.UtcNow);
                    rateLimited++;
                    TimeSpan pause = Backoff.Next(rateLimited, wait);
                    lock (gate) blockedUntilUtc = DateTime.UtcNow + pause;
                    Error = "Asked too often. Trying again in " + Format.Left(pause) + ".";
                    return;
                }
                if (code == 401 || code == 403)
                {
                    Error = "Login not accepted. Open " + (claude ? "Claude Code" : "the Codex app") + " to renew it.";
                    return;
                }
                if (!reply.IsSuccessStatusCode) { Error = "The server answered with error " + code + "."; return; }

                string body = await reply.Content.ReadAsStringAsync().ConfigureAwait(false);
                Limits = claude ? Parse.Claude(body) : Parse.Codex(body);
                System.Threading.Interlocked.Exchange(ref updatedTicks, DateTime.UtcNow.Ticks);
                rateLimited = 0;
                Error = null;
            }
        }
    }
}
