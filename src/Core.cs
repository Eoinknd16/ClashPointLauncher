// ClashPoint Games Launcher - core (no UI). Catalog, release feeds, install/update, state.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

namespace ClashPoint
{
    public static class Const
    {
        // Where the launcher reads its list of projects. Change here if the launcher repo is named differently.
        public const string DefaultCatalogUrl = "https://raw.githubusercontent.com/Eoinknd16/ClashPointLauncher/main/catalog.json";
        public const string DefaultLauncherRepo = "Eoinknd16/ClashPointLauncher";
        public const string DefaultLauncherAsset = "ClashPointGames-Launcher.exe";
        public static string Version
        {
            get
            {
                Version v = Assembly.GetExecutingAssembly().GetName().Version;
                return v.Major + "." + v.Minor + "." + v.Build;
            }
        }
    }

    public static class Util
    {
        public static string Env(string k)
        {
            string v = Environment.GetEnvironmentVariable(k);
            return string.IsNullOrEmpty(v) ? null : v;
        }

        public static string Sanitize(string s)
        {
            if (string.IsNullOrEmpty(s)) return "unknown";
            StringBuilder sb = new StringBuilder();
            foreach (char c in s)
                sb.Append(char.IsLetterOrDigit(c) || c == '.' || c == '-' || c == '_' || c == '+' ? c : '_');
            string r = sb.ToString().Trim('.');
            if (r.Length == 0) r = "x";
            if (r.Length > 64) r = r.Substring(0, 64);
            return r;
        }

        public static string Bytes(long b)
        {
            if (b < 0) b = 0;
            if (b < 1024) return b + " B";
            double k = b / 1024.0;
            if (k < 1024) return k.ToString("0") + " KB";
            double m = k / 1024.0;
            if (m < 1024) return m.ToString("0.0", CultureInfo.InvariantCulture) + " MB";
            return (m / 1024.0).ToString("0.00", CultureInfo.InvariantCulture) + " GB";
        }

        public static Regex Glob(string g)
        {
            return new Regex("^" + Regex.Escape(g).Replace("\\*", ".*").Replace("\\?", ".") + "$", RegexOptions.IgnoreCase);
        }

        public static bool SameHash(string a, string b)
        {
            return a != null && b != null && string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);
        }

        public static bool SafeRel(string rel)
        {
            if (string.IsNullOrEmpty(rel)) return false;
            if (Path.IsPathRooted(rel) || rel.Contains(":")) return false;
            foreach (string part in rel.Replace('\\', '/').Split('/'))
                if (part == "..") return false;
            return true;
        }

        public static void TryDelete(string dir)
        {
            try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { }
        }

        public static void WriteAtomic(string path, string text)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string tmp = path + ".tmp";
            File.WriteAllText(tmp, text, new UTF8Encoding(false));
            if (File.Exists(path)) File.Delete(path);
            File.Move(tmp, path);
        }

        public static Version ParseVersion(string tag)
        {
            if (tag == null) return null;
            Match m = Regex.Match(tag, @"\d+(\.\d+){0,3}");
            if (!m.Success) return null;
            string s = m.Value;
            if (!s.Contains(".")) s += ".0";
            Version v;
            return System.Version.TryParse(s, out v) ? v : null;
        }
    }

    public static class J
    {
        static readonly JavaScriptSerializer S = new JavaScriptSerializer { MaxJsonLength = int.MaxValue, RecursionLimit = 64 };

        public static Dictionary<string, object> Parse(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return null;
            try { return S.DeserializeObject(s) as Dictionary<string, object>; } catch { return null; }
        }
        public static object ParseAny(string s)
        {
            try { return S.DeserializeObject(s); } catch { return null; }
        }
        public static string Write(object o) { return S.Serialize(o); }

        public static string Str(Dictionary<string, object> d, string k, string def = null)
        {
            object v;
            if (d == null || !d.TryGetValue(k, out v) || v == null) return def;
            return Convert.ToString(v, CultureInfo.InvariantCulture);
        }
        public static bool Bool(Dictionary<string, object> d, string k, bool def = false)
        {
            object v;
            if (d == null || !d.TryGetValue(k, out v) || v == null) return def;
            if (v is bool) return (bool)v;
            bool b;
            return bool.TryParse(Convert.ToString(v), out b) ? b : def;
        }
        public static long Long(Dictionary<string, object> d, string k, long def = 0)
        {
            object v;
            if (d == null || !d.TryGetValue(k, out v) || v == null) return def;
            try { return Convert.ToInt64(v, CultureInfo.InvariantCulture); } catch { return def; }
        }
        public static Dictionary<string, object> Obj(Dictionary<string, object> d, string k)
        {
            object v;
            if (d == null || !d.TryGetValue(k, out v)) return null;
            return v as Dictionary<string, object>;
        }
        public static List<object> Arr(Dictionary<string, object> d, string k)
        {
            object v;
            if (d == null || !d.TryGetValue(k, out v) || v == null) return new List<object>();
            if (v is object[]) return new List<object>((object[])v);
            if (v is System.Collections.ArrayList) return ((System.Collections.ArrayList)v).Cast<object>().ToList();
            List<object> l = v as List<object>;
            return l ?? new List<object>();
        }
    }

    public static class Paths
    {
        public static readonly string Root = Util.Env("CPG_HOME") ??
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ClashPointGames");
        public static string Data { get { return Path.Combine(Root, "Launcher"); } }
        public static string Cache { get { return Path.Combine(Data, "cache"); } }
        public static string Art { get { return Path.Combine(Data, "art"); } }
        public static string Downloads { get { return Path.Combine(Root, "Downloads"); } }
        public static string DefaultInstallRoot { get { return Path.Combine(Root, "Apps"); } }
    }

    public static class Log
    {
        static readonly object L = new object();
        public static void Write(string msg)
        {
            try
            {
                lock (L)
                {
                    Directory.CreateDirectory(Paths.Data);
                    string f = Path.Combine(Paths.Data, "log.txt");
                    if (File.Exists(f) && new FileInfo(f).Length > 400000)
                    {
                        string[] lines = File.ReadAllLines(f);
                        File.WriteAllLines(f, lines.Skip(lines.Length / 2).ToArray());
                    }
                    File.AppendAllText(f, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + msg + Environment.NewLine);
                }
            }
            catch { }
        }
    }

    // ------------------------------------------------------------------ settings
    public class Settings
    {
        public string InstallRoot = Paths.DefaultInstallRoot;
        public bool KeepOpen = true;
        public bool CheckOnStart = true;
        public bool Prerelease = false;
        public string CatalogUrl = "";
        public int CheckMinutes = 30;
        string tokenEnc = "";

        public string Token
        {
            get
            {
                try
                {
                    if (string.IsNullOrEmpty(tokenEnc)) return "";
                    if (tokenEnc.StartsWith("dpapi:"))
                        return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(tokenEnc.Substring(6)), null, DataProtectionScope.CurrentUser));
                    if (tokenEnc.StartsWith("plain:"))
                        return Encoding.UTF8.GetString(Convert.FromBase64String(tokenEnc.Substring(6)));
                }
                catch { }
                return "";
            }
            set
            {
                if (string.IsNullOrEmpty(value)) { tokenEnc = ""; return; }
                try
                {
                    tokenEnc = "dpapi:" + Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(value), null, DataProtectionScope.CurrentUser));
                }
                catch { tokenEnc = "plain:" + Convert.ToBase64String(Encoding.UTF8.GetBytes(value)); }
            }
        }

        public string EffectiveCatalogUrl
        {
            get { return Util.Env("CPG_CATALOG") ?? (string.IsNullOrWhiteSpace(CatalogUrl) ? Const.DefaultCatalogUrl : CatalogUrl.Trim()); }
        }

        static string FilePath { get { return Path.Combine(Paths.Data, "settings.json"); } }

        public static Settings Load()
        {
            Settings s = new Settings();
            try
            {
                Dictionary<string, object> d = J.Parse(File.Exists(FilePath) ? File.ReadAllText(FilePath) : null);
                if (d != null)
                {
                    string ir = J.Str(d, "installRoot");
                    if (!string.IsNullOrWhiteSpace(ir)) s.InstallRoot = ir;
                    s.KeepOpen = J.Bool(d, "keepOpen", true);
                    s.CheckOnStart = J.Bool(d, "checkOnStart", true);
                    s.Prerelease = J.Bool(d, "prerelease", false);
                    s.CatalogUrl = J.Str(d, "catalogUrl", "");
                    s.CheckMinutes = (int)Math.Max(5, J.Long(d, "checkMinutes", 30));
                    s.tokenEnc = J.Str(d, "token", "");
                }
            }
            catch (Exception e) { Log.Write("settings load: " + e.Message); }
            return s;
        }

        public void Save()
        {
            try
            {
                Dictionary<string, object> d = new Dictionary<string, object>();
                d["installRoot"] = InstallRoot;
                d["keepOpen"] = KeepOpen;
                d["checkOnStart"] = CheckOnStart;
                d["prerelease"] = Prerelease;
                d["catalogUrl"] = CatalogUrl;
                d["checkMinutes"] = CheckMinutes;
                d["token"] = tokenEnc;
                Util.WriteAtomic(FilePath, J.Write(d));
            }
            catch (Exception e) { Log.Write("settings save: " + e.Message); }
        }
    }

    // ------------------------------------------------------------------ catalog
    public class Project
    {
        public string Id, Name, Kind = "app", Tagline = "", Description = "", Accent = "#E5384F";
        public string Icon, Banner, Website, Steam;
        public string Repo, Manifest, Asset, Exe, Args, Badge;
        public bool ComingSoon, Prerelease;
        public string[] Preserve = new string[0];
        public bool Orphan; // installed but no longer in the catalog

        public static Project FromJson(Dictionary<string, object> d)
        {
            Project p = new Project();
            p.Id = (J.Str(d, "id", "") ?? "").ToLowerInvariant();
            if (!Regex.IsMatch(p.Id, @"^[a-z0-9][a-z0-9._-]{0,40}$")) return null;
            p.Name = J.Str(d, "name", p.Id);
            p.Kind = (J.Str(d, "kind", "app") ?? "app").ToLowerInvariant();
            if (p.Kind != "game" && p.Kind != "app" && p.Kind != "tool") p.Kind = "app";
            p.Tagline = J.Str(d, "tagline", "");
            p.Description = J.Str(d, "description", "");
            string acc = J.Str(d, "accent", "#E5384F");
            p.Accent = Regex.IsMatch(acc, "^#[0-9a-fA-F]{6}$") ? acc : "#E5384F";
            p.Icon = Url(J.Str(d, "icon"));
            p.Banner = Url(J.Str(d, "banner"));
            p.Website = Url(J.Str(d, "website"));
            p.Steam = Url(J.Str(d, "steam"));
            p.Badge = J.Str(d, "badge");
            p.ComingSoon = J.Bool(d, "comingSoon", false);
            p.Prerelease = J.Bool(d, "prerelease", false);
            p.Asset = J.Str(d, "asset");
            p.Args = J.Str(d, "args");
            string exe = J.Str(d, "exe");
            if (!string.IsNullOrEmpty(exe))
            {
                if (!Util.SafeRel(exe)) { Log.Write("catalog: bad exe path for " + p.Id); return null; }
                p.Exe = exe.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar);
            }
            List<string> keep = new List<string>();
            foreach (object o in J.Arr(d, "preserve"))
            {
                string r = Convert.ToString(o);
                if (Util.SafeRel(r)) keep.Add(r.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar));
            }
            p.Preserve = keep.ToArray();
            string repo = J.Str(d, "repo");
            if (!string.IsNullOrEmpty(repo) && Regex.IsMatch(repo, @"^[\w.-]+/[\w.-]+$")) p.Repo = repo;
            string man = Url(J.Str(d, "manifest"));
            if (man != null) p.Manifest = man;
            if (p.Repo == null && p.Manifest == null && !p.ComingSoon) { Log.Write("catalog: " + p.Id + " has no repo or manifest"); return null; }
            return p;
        }

        static string Url(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return null;
            s = s.Trim();
            return s.StartsWith("https://") || s.StartsWith("http://") ? s : null;
        }

        public bool HasSource { get { return Repo != null || Manifest != null; } }
    }

    public class Catalog
    {
        public List<Project> Projects = new List<Project>();
        public string LauncherRepo = Const.DefaultLauncherRepo;
        public string LauncherAsset = Const.DefaultLauncherAsset;
        public string Notice;

        public static Catalog Parse(string json)
        {
            Dictionary<string, object> d = J.Parse(json);
            if (d == null) return null;
            Catalog c = new Catalog();
            Dictionary<string, object> l = J.Obj(d, "launcher");
            if (l != null)
            {
                string r = J.Str(l, "repo");
                if (r != null && Regex.IsMatch(r, @"^[\w.-]+/[\w.-]+$")) c.LauncherRepo = r;
                c.LauncherAsset = J.Str(l, "asset", c.LauncherAsset);
            }
            c.Notice = J.Str(d, "notice");
            HashSet<string> seen = new HashSet<string>();
            foreach (object o in J.Arr(d, "projects"))
            {
                Dictionary<string, object> pd = o as Dictionary<string, object>;
                if (pd == null) continue;
                Project p = Project.FromJson(pd);
                if (p != null && seen.Add(p.Id)) c.Projects.Add(p);
            }
            return c;
        }

        public static Catalog Embedded()
        {
            try
            {
                using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("catalog.json"))
                {
                    if (s == null) return new Catalog();
                    using (StreamReader r = new StreamReader(s, Encoding.UTF8)) return Parse(r.ReadToEnd()) ?? new Catalog();
                }
            }
            catch { return new Catalog(); }
        }
    }

    // ------------------------------------------------------------------ network
    public class Job
    {
        public volatile bool Cancelled;
        public volatile string Phase = "Starting";
        public long Done, Total;
        public string Error;
        public volatile bool Finished;
    }

    public class HttpResult
    {
        public int Status;
        public string Body, Etag, Error;
    }

    public static class Net
    {
        public static string ApiBase { get { return (Util.Env("CPG_GITHUB_API") ?? "https://api.github.com").TrimEnd('/'); } }

        static Net()
        {
            try { ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072 | (SecurityProtocolType)12288; }
            catch { try { ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072; } catch { } }
            ServicePointManager.DefaultConnectionLimit = 12;
        }

        static bool Trusted(Uri u)
        {
            string h = u.Host.ToLowerInvariant();
            return h == new Uri(ApiBase).Host.ToLowerInvariant() || h == "api.github.com" || h == "github.com";
        }

        // Follows redirects by hand so a token is never sent to the storage host a release asset redirects to.
        static HttpWebResponse Send(string url, string accept, string token, string etag)
        {
            Uri u = new Uri(url);
            for (int hop = 0; hop < 8; hop++)
            {
                HttpWebRequest r = (HttpWebRequest)WebRequest.Create(u);
                r.UserAgent = "ClashPointGamesLauncher/" + Const.Version;
                r.Accept = accept ?? "*/*";
                r.AllowAutoRedirect = false;
                r.Timeout = 20000;
                r.ReadWriteTimeout = 30000;
                r.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
                if (!string.IsNullOrEmpty(token) && Trusted(u)) r.Headers["Authorization"] = "Bearer " + token;
                if (!string.IsNullOrEmpty(etag) && hop == 0) r.Headers["If-None-Match"] = etag;
                HttpWebResponse resp;
                try { resp = (HttpWebResponse)r.GetResponse(); }
                catch (WebException e)
                {
                    if (e.Response == null) throw;
                    resp = (HttpWebResponse)e.Response;
                }
                int code = (int)resp.StatusCode;
                if (code == 301 || code == 302 || code == 303 || code == 307 || code == 308)
                {
                    string loc = resp.Headers["Location"];
                    resp.Close();
                    if (string.IsNullOrEmpty(loc)) throw new WebException("Redirect without location");
                    u = new Uri(u, loc);
                    continue;
                }
                return resp;
            }
            throw new WebException("Too many redirects");
        }

        public static HttpResult GetText(string url, string accept, string token, string etag)
        {
            HttpResult res = new HttpResult();
            try
            {
                using (HttpWebResponse resp = Send(url, accept, token, etag))
                {
                    res.Status = (int)resp.StatusCode;
                    res.Etag = resp.Headers["ETag"];
                    if (res.Status == 304) return res;
                    if (res.Status >= 400)
                    {
                        res.Error = Explain(resp);
                        return res;
                    }
                    using (Stream s = resp.GetResponseStream())
                    using (StreamReader r = new StreamReader(s, Encoding.UTF8))
                    {
                        char[] buf = new char[8192];
                        StringBuilder sb = new StringBuilder();
                        int n;
                        while ((n = r.Read(buf, 0, buf.Length)) > 0)
                        {
                            sb.Append(buf, 0, n);
                            if (sb.Length > 8 * 1024 * 1024) { res.Error = "Response too large"; return res; }
                        }
                        res.Body = sb.ToString();
                    }
                }
            }
            catch (Exception e)
            {
                res.Status = 0;
                res.Error = "Can't reach the server (" + e.Message + ")";
            }
            return res;
        }

        static string Explain(HttpWebResponse resp)
        {
            int code = (int)resp.StatusCode;
            if ((code == 403 || code == 429) && resp.Headers["X-RateLimit-Remaining"] == "0")
                return "GitHub rate limit reached. Try again later, or add a GitHub token in Settings.";
            if (code == 404) return "Not found (HTTP 404). The repo may be private or have no releases yet.";
            return "HTTP " + code + " " + resp.StatusDescription;
        }

        // Streams to destFile, returns lowercase SHA-256 of what was written.
        public static string Download(string url, string accept, string token, string destFile, Job job)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(destFile));
            using (HttpWebResponse resp = Send(url, accept, token, null))
            {
                if ((int)resp.StatusCode >= 400) throw new IOException(Explain(resp));
                long total = resp.ContentLength;
                job.Done = 0;
                job.Total = total > 0 ? total : 0;
                using (SHA256 sha = SHA256.Create())
                using (Stream src = resp.GetResponseStream())
                using (FileStream dst = new FileStream(destFile, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    byte[] buf = new byte[81920];
                    int n;
                    while ((n = src.Read(buf, 0, buf.Length)) > 0)
                    {
                        if (job.Cancelled) throw new OperationCanceledException();
                        dst.Write(buf, 0, n);
                        sha.TransformBlock(buf, 0, n, null, 0);
                        job.Done += n;
                    }
                    sha.TransformFinalBlock(new byte[0], 0, 0);
                    if (total > 0 && job.Done != total) throw new IOException("The download was cut short. Try again.");
                    return BitConverter.ToString(sha.Hash).Replace("-", "").ToLowerInvariant();
                }
            }
        }
    }

    // ------------------------------------------------------------------ releases
    public class Release
    {
        public string Tag, Name, Notes, Published;
        public string AssetName, AssetUrl, AssetApi, Sha256, ChecksumUrl, ChecksumName;
        public long Size;
        public bool Prerelease, FromCache;
        public string DownloadUrl(bool useApi) { return useApi && AssetApi != null ? AssetApi : AssetUrl; }
    }

    public static class Releases
    {
        public static Release Fetch(Project p, Settings s, out string error)
        {
            error = null;
            if (p.Manifest != null) return FetchManifest(p, s, out error);
            if (p.Repo != null) return FetchGitHub(p, s, out error);
            error = "No source configured";
            return null;
        }

        class CacheEntry { public string Url, Etag, Body; }

        static CacheEntry LoadCache(string key)
        {
            try
            {
                string f = Path.Combine(Paths.Cache, Util.Sanitize(key) + ".json");
                if (!File.Exists(f)) return null;
                Dictionary<string, object> d = J.Parse(File.ReadAllText(f));
                if (d == null) return null;
                return new CacheEntry { Url = J.Str(d, "url"), Etag = J.Str(d, "etag"), Body = J.Str(d, "body") };
            }
            catch { return null; }
        }

        static void SaveCache(string key, string url, string etag, string body)
        {
            try
            {
                Dictionary<string, object> d = new Dictionary<string, object>();
                d["url"] = url; d["etag"] = etag; d["body"] = body;
                Util.WriteAtomic(Path.Combine(Paths.Cache, Util.Sanitize(key) + ".json"), J.Write(d));
            }
            catch { }
        }

        // Shared conditional GET: a 304 does not count against GitHub's rate limit.
        static string CachedGet(string key, string url, string accept, string token, out bool fromCache, out string error)
        {
            fromCache = false; error = null;
            CacheEntry c = LoadCache(key);
            string etag = c != null && c.Url == url ? c.Etag : null;
            HttpResult r = Net.GetText(url, accept, token, etag);
            if (r.Status == 200 && r.Body != null)
            {
                SaveCache(key, url, r.Etag, r.Body);
                return r.Body;
            }
            if (r.Status == 304 && c != null) return c.Body;
            error = r.Error ?? ("HTTP " + r.Status);
            if (c != null && c.Url == url && c.Body != null) { fromCache = true; return c.Body; }
            return null;
        }

        static Release FetchGitHub(Project p, Settings s, out string error)
        {
            bool pre = p.Prerelease || s.Prerelease;
            string url = Net.ApiBase + "/repos/" + p.Repo + (pre ? "/releases?per_page=10" : "/releases/latest");
            bool fromCache;
            string body = CachedGet(p.Id + ".release", url, "application/vnd.github+json", s.Token, out fromCache, out error);
            if (body == null) return null;
            Dictionary<string, object> rel = null;
            if (pre)
            {
                object arr = J.ParseAny(body);
                System.Collections.IEnumerable list = arr as System.Collections.IEnumerable;
                if (list != null)
                    foreach (object o in list)
                    {
                        Dictionary<string, object> d = o as Dictionary<string, object>;
                        if (d != null && !J.Bool(d, "draft")) { rel = d; break; }
                    }
            }
            else rel = J.Parse(body);
            if (rel == null) { error = "Unexpected reply from GitHub."; return null; }
            Release r = ParseGitHub(rel, p.Asset);
            if (r == null) { error = "The latest release has no matching download" + (p.Asset != null ? " (" + p.Asset + ")" : " (.zip or .exe)") + "."; return null; }
            r.FromCache = fromCache;
            return r;
        }

        public static Release ParseGitHub(Dictionary<string, object> rel, string assetGlob)
        {
            Release r = new Release();
            r.Tag = J.Str(rel, "tag_name", "");
            r.Name = J.Str(rel, "name", r.Tag);
            r.Notes = J.Str(rel, "body", "");
            r.Published = J.Str(rel, "published_at", "");
            r.Prerelease = J.Bool(rel, "prerelease");
            if (r.Tag == "") return null;
            List<Dictionary<string, object>> assets = new List<Dictionary<string, object>>();
            foreach (object o in J.Arr(rel, "assets"))
            {
                Dictionary<string, object> a = o as Dictionary<string, object>;
                if (a != null && J.Str(a, "state", "uploaded") == "uploaded") assets.Add(a);
            }
            Dictionary<string, object> pick = null;
            if (!string.IsNullOrEmpty(assetGlob))
            {
                Regex g = Util.Glob(assetGlob);
                pick = assets.Where(a => g.IsMatch(J.Str(a, "name", ""))).OrderBy(a => J.Str(a, "name", "")).FirstOrDefault();
            }
            else
            {
                pick = assets.Where(a => J.Str(a, "name", "").EndsWith(".zip", StringComparison.OrdinalIgnoreCase)).OrderBy(a => J.Str(a, "name", "")).FirstOrDefault()
                    ?? assets.Where(a => J.Str(a, "name", "").EndsWith(".exe", StringComparison.OrdinalIgnoreCase)).OrderBy(a => J.Str(a, "name", "")).FirstOrDefault();
            }
            if (pick == null) return null;
            r.AssetName = J.Str(pick, "name", "");
            r.AssetUrl = J.Str(pick, "browser_download_url");
            r.AssetApi = J.Str(pick, "url");
            r.Size = J.Long(pick, "size");
            string digest = J.Str(pick, "digest", "");
            if (digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase)) r.Sha256 = digest.Substring(7).ToLowerInvariant();
            if (r.AssetUrl == null) return null;
            // A checksum file published next to the asset (used when GitHub gives no digest).
            Dictionary<string, object> sum = assets.FirstOrDefault(a =>
            {
                string n = J.Str(a, "name", "").ToLowerInvariant();
                return n == r.AssetName.ToLowerInvariant() + ".sha256" || n == r.AssetName.ToLowerInvariant() + ".sha256sum"
                    || n == "sha256sums" || n == "sha256sums.txt" || n == "checksums.txt" || n == "checksums.sha256";
            });
            if (sum != null) { r.ChecksumUrl = J.Str(sum, "browser_download_url"); r.ChecksumName = J.Str(sum, "name"); }
            return r;
        }

        static Release FetchManifest(Project p, Settings s, out string error)
        {
            bool fromCache;
            string body = CachedGet(p.Id + ".release", p.Manifest, "application/json", null, out fromCache, out error);
            if (body == null) return null;
            Dictionary<string, object> d = J.Parse(body);
            if (d == null) { error = "The update manifest isn't valid JSON."; return null; }
            Release r = new Release();
            r.Tag = J.Str(d, "version", "");
            r.Name = J.Str(d, "name", r.Tag);
            r.Notes = J.Str(d, "notes", "");
            r.Published = J.Str(d, "published", "");
            r.Sha256 = (J.Str(d, "sha256") ?? "").ToLowerInvariant();
            if (r.Sha256 == "") r.Sha256 = null;
            r.Size = J.Long(d, "size");
            string u = J.Str(d, "url");
            if (r.Tag == "" || u == null) { error = "The update manifest needs \"version\" and \"url\"."; return null; }
            try { r.AssetUrl = new Uri(new Uri(p.Manifest), u).ToString(); } catch { error = "Bad url in update manifest."; return null; }
            r.AssetName = Path.GetFileName(new Uri(r.AssetUrl).AbsolutePath);
            if (string.IsNullOrEmpty(r.AssetName)) r.AssetName = p.Id + ".zip";
            r.FromCache = fromCache;
            return r;
        }

        public static string ResolveChecksum(Release r, string token)
        {
            if (r.Sha256 != null) return r.Sha256;
            if (r.ChecksumUrl == null) return null;
            HttpResult h = Net.GetText(r.ChecksumUrl, "text/plain", token, null);
            if (h.Body == null) return null;
            foreach (string raw in h.Body.Split('\n'))
            {
                string line = raw.Trim();
                Match m = Regex.Match(line, @"^([0-9a-fA-F]{64})(?:\s+\*?(.+))?$");
                if (!m.Success) continue;
                string file = m.Groups[2].Success ? m.Groups[2].Value.Trim() : null;
                if (file == null || string.Equals(Path.GetFileName(file), r.AssetName, StringComparison.OrdinalIgnoreCase))
                    return m.Groups[1].Value.ToLowerInvariant();
            }
            return null;
        }

        public static bool NeedsUpdate(Installed i, Release r)
        {
            if (i == null || r == null) return false;
            if (!string.Equals(i.Version, r.Tag, StringComparison.Ordinal)) return true;
            return r.Sha256 != null && i.Sha256 != null && !Util.SameHash(r.Sha256, i.Sha256);
        }
    }

    // ------------------------------------------------------------------ state + install
    public class Installed
    {
        public string Id, Name, Kind, Accent, Version, Dir, Exe, Asset, Sha256, InstalledAt;
        public bool Verified;
        public long Size;
        public string AppRoot { get { return Directory.GetParent(Dir).FullName; } }
    }

    public class State
    {
        readonly object L = new object();
        public Dictionary<string, Installed> Apps = new Dictionary<string, Installed>();
        static string FilePath { get { return Path.Combine(Paths.Data, "state.json"); } }

        public Installed Get(string id) { lock (L) { Installed i; return Apps.TryGetValue(id, out i) ? i : null; } }
        public List<Installed> All() { lock (L) { return Apps.Values.ToList(); } }
        public void Set(Installed i) { lock (L) { Apps[i.Id] = i; Save(); } }
        public void Remove(string id) { lock (L) { Apps.Remove(id); Save(); } }

        public static State Load()
        {
            State st = new State();
            try
            {
                Dictionary<string, object> d = J.Parse(File.Exists(FilePath) ? File.ReadAllText(FilePath) : null);
                foreach (object o in J.Arr(d, "apps"))
                {
                    Dictionary<string, object> a = o as Dictionary<string, object>;
                    if (a == null) continue;
                    Installed i = new Installed
                    {
                        Id = J.Str(a, "id"), Name = J.Str(a, "name"), Kind = J.Str(a, "kind", "app"), Accent = J.Str(a, "accent", "#E5384F"),
                        Version = J.Str(a, "version"), Dir = J.Str(a, "dir"), Exe = J.Str(a, "exe"), Asset = J.Str(a, "asset"),
                        Sha256 = J.Str(a, "sha256"), InstalledAt = J.Str(a, "installedAt"), Verified = J.Bool(a, "verified"), Size = J.Long(a, "size")
                    };
                    if (i.Id != null && i.Dir != null && i.Exe != null) st.Apps[i.Id] = i;
                }
            }
            catch (Exception e) { Log.Write("state load: " + e.Message); }
            return st;
        }

        void Save()
        {
            List<object> list = new List<object>();
            foreach (Installed i in Apps.Values)
            {
                Dictionary<string, object> a = new Dictionary<string, object>();
                a["id"] = i.Id; a["name"] = i.Name; a["kind"] = i.Kind; a["accent"] = i.Accent; a["version"] = i.Version;
                a["dir"] = i.Dir; a["exe"] = i.Exe; a["asset"] = i.Asset; a["sha256"] = i.Sha256; a["installedAt"] = i.InstalledAt;
                a["verified"] = i.Verified; a["size"] = i.Size;
                list.Add(a);
            }
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["apps"] = list;
            Util.WriteAtomic(FilePath, J.Write(d));
        }
    }

    public static class Runner
    {
        static readonly Dictionary<string, Process> procs = new Dictionary<string, Process>();

        public static void Launch(Installed i, string args)
        {
            string exe = Path.Combine(i.Dir, i.Exe);
            if (!File.Exists(exe)) throw new FileNotFoundException("The program file is missing. Use Repair to download it again.");
            ProcessStartInfo psi = new ProcessStartInfo(exe);
            psi.WorkingDirectory = Path.GetDirectoryName(exe);
            psi.UseShellExecute = true;
            if (!string.IsNullOrEmpty(args)) psi.Arguments = args;
            Process p = Process.Start(psi);
            lock (procs) procs[i.Id] = p;
        }

        public static bool IsRunning(string id)
        {
            lock (procs)
            {
                Process p;
                if (!procs.TryGetValue(id, out p) || p == null) return false;
                try { return !p.HasExited; } catch { return false; }
            }
        }
    }

    public static class Installer
    {
        public static Installed Install(Project p, Release r, Settings s, State st, Job job)
        {
            if (r == null) throw new InvalidOperationException("No release information yet.");
            if (Runner.IsRunning(p.Id)) throw new InvalidOperationException(p.Name + " is running. Close it first.");
            string name = r.AssetName.ToLowerInvariant();
            bool isZip = name.EndsWith(".zip"), isExe = name.EndsWith(".exe");
            if (!isZip && !isExe) throw new InvalidOperationException("Unsupported download type: " + r.AssetName);

            string root = s.InstallRoot;
            string appDir = Path.Combine(root, p.Id);
            Directory.CreateDirectory(appDir);
            Directory.CreateDirectory(Paths.Downloads);
            CheckSpace(root, r.Size);

            job.Phase = "Checking";
            string expect = Releases.ResolveChecksum(r, s.Token);
            string safeTag = Util.Sanitize(r.Tag);
            string file = Path.Combine(Paths.Downloads, p.Id + "-" + safeTag + "-" + Util.Sanitize(r.AssetName));
            string part = file + ".part";

            string stage = null;
            try
            {
                job.Phase = "Downloading";
                bool api = !string.IsNullOrEmpty(s.Token) && r.AssetApi != null;
                string actual = Net.Download(r.DownloadUrl(api), api ? "application/octet-stream" : "*/*", s.Token, part, job);
                if (expect != null && !Util.SameHash(expect, actual))
                    throw new IOException("The download failed its SHA-256 check, so it was thrown away. Nothing was changed.");
                if (File.Exists(file)) File.Delete(file);
                File.Move(part, file);

                job.Phase = "Installing";
                stage = Path.Combine(appDir, ".stage-" + Guid.NewGuid().ToString("N").Substring(0, 8));
                Directory.CreateDirectory(stage);
                if (isZip) ExtractSafe(file, stage, job);
                else File.Copy(file, Path.Combine(stage, Util.Sanitize(r.AssetName)));
                Flatten(stage);
                string exeRel = ResolveExe(p, stage);

                string target = Path.Combine(appDir, safeTag);
                Installed old = st.Get(p.Id);
                if (Directory.Exists(target))
                {
                    try { Directory.Delete(target, true); }
                    catch (Exception) { throw new IOException("Couldn't replace the existing files. Close " + p.Name + " and try again."); }
                }
                Directory.Move(stage, target);
                stage = null;

                if (old != null && old.Dir != null && !string.Equals(old.Dir, target, StringComparison.OrdinalIgnoreCase))
                    foreach (string rel in p.Preserve) CopyPreserved(old.Dir, target, rel);

                Installed ni = new Installed
                {
                    Id = p.Id, Name = p.Name, Kind = p.Kind, Accent = p.Accent, Version = r.Tag, Dir = target, Exe = exeRel,
                    Asset = r.AssetName, Sha256 = expect ?? actual, Verified = expect != null,
                    InstalledAt = DateTime.UtcNow.ToString("o"), Size = DirSize(target)
                };
                st.Set(ni);
                CleanOld(appDir, safeTag);
                try { File.Delete(file); } catch { }
                job.Phase = "Done";
                return ni;
            }
            catch
            {
                try { if (File.Exists(part)) File.Delete(part); } catch { }
                if (stage != null) Util.TryDelete(stage);
                throw;
            }
        }

        public static void Uninstall(Project p, State st)
        {
            if (Runner.IsRunning(p.Id)) throw new InvalidOperationException(p.Name + " is running. Close it first.");
            Installed i = st.Get(p.Id);
            if (i == null) return;
            string appRoot = i.AppRoot;
            if (!string.Equals(Path.GetFileName(appRoot), p.Id, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Refusing to delete an unexpected folder: " + appRoot);
            try { if (Directory.Exists(appRoot)) Directory.Delete(appRoot, true); }
            catch (Exception) { throw new IOException("Some files are still in use. Close " + p.Name + " and try again."); }
            st.Remove(p.Id);
        }

        public static void CleanOld(string appDir, string keepName)
        {
            try
            {
                foreach (string d in Directory.GetDirectories(appDir))
                    if (!string.Equals(Path.GetFileName(d), keepName, StringComparison.OrdinalIgnoreCase)) Util.TryDelete(d);
            }
            catch { }
        }

        public static void CleanupAll(State st)
        {
            foreach (Installed i in st.All())
            {
                try { if (Directory.Exists(i.AppRoot)) CleanOld(i.AppRoot, Path.GetFileName(i.Dir)); } catch { }
            }
        }

        static void CheckSpace(string root, long size)
        {
            try
            {
                string full = Path.GetFullPath(root);
                DriveInfo di = new DriveInfo(Path.GetPathRoot(full));
                if (size > 0 && di.AvailableFreeSpace < size * 3)
                    throw new IOException("Not enough free disk space on " + di.Name + " (need about " + Util.Bytes(size * 3) + ").");
            }
            catch (IOException) { throw; }
            catch { }
        }

        public static void ExtractSafe(string zip, string dest, Job job)
        {
            string destFull = Path.GetFullPath(dest).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            using (ZipArchive za = ZipFile.OpenRead(zip))
            {
                long total = 0;
                foreach (ZipArchiveEntry e in za.Entries) total += e.Length;
                job.Done = 0; job.Total = total;
                foreach (ZipArchiveEntry e in za.Entries)
                {
                    if (job.Cancelled) throw new OperationCanceledException();
                    string rel = e.FullName.Replace('\\', '/');
                    string full = Path.GetFullPath(Path.Combine(dest, rel.Replace('/', Path.DirectorySeparatorChar)));
                    if (!full.StartsWith(destFull, StringComparison.OrdinalIgnoreCase) && full + Path.DirectorySeparatorChar != destFull)
                        throw new IOException("The download contains an unsafe path (" + e.FullName + ") and was rejected.");
                    if (rel.EndsWith("/") || e.Name.Length == 0) { Directory.CreateDirectory(full); continue; }
                    Directory.CreateDirectory(Path.GetDirectoryName(full));
                    e.ExtractToFile(full, true);
                    job.Done += e.Length;
                }
            }
        }

        // If the zip wraps everything in a single folder, lift the contents up one level.
        public static void Flatten(string dir)
        {
            for (int guard = 0; guard < 3; guard++)
            {
                string[] files = Directory.GetFiles(dir);
                string[] dirs = Directory.GetDirectories(dir);
                if (files.Length != 0 || dirs.Length != 1) return;
                string inner = dirs[0];
                string tmp = Path.Combine(dir, ".lift-" + Guid.NewGuid().ToString("N").Substring(0, 6));
                Directory.Move(inner, tmp);
                foreach (string f in Directory.GetFiles(tmp)) File.Move(f, Path.Combine(dir, Path.GetFileName(f)));
                foreach (string d in Directory.GetDirectories(tmp)) Directory.Move(d, Path.Combine(dir, Path.GetFileName(d)));
                Directory.Delete(tmp, true);
            }
        }

        static string ResolveExe(Project p, string dir)
        {
            if (!string.IsNullOrEmpty(p.Exe))
            {
                if (File.Exists(Path.Combine(dir, p.Exe))) return p.Exe;
                throw new IOException("The download doesn't contain " + p.Exe + ". The catalog entry may be wrong.");
            }
            List<string> exes = Directory.GetFiles(dir, "*.exe").Select(f => Path.GetFileName(f))
                .Where(n => !Regex.IsMatch(n, @"^(UnityCrashHandler|unins|vc_?redist|dxsetup|crashpad|CrashReport)", RegexOptions.IgnoreCase)).ToList();
            if (exes.Count == 1) return exes[0];
            string key = Regex.Replace(p.Id, "[^a-z0-9]", "");
            List<string> named = exes.Where(n => Regex.Replace(Path.GetFileNameWithoutExtension(n).ToLowerInvariant(), "[^a-z0-9]", "").Contains(key)).ToList();
            if (named.Count == 1) return named[0];
            throw new IOException("Couldn't tell which .exe to start. Add \"exe\" to this project's catalog entry.");
        }

        static void CopyPreserved(string oldDir, string newDir, string rel)
        {
            try
            {
                string src = Path.Combine(oldDir, rel), dst = Path.Combine(newDir, rel);
                if (File.Exists(src)) { Directory.CreateDirectory(Path.GetDirectoryName(dst)); File.Copy(src, dst, true); }
                else if (Directory.Exists(src)) CopyDir(src, dst);
            }
            catch (Exception e) { Log.Write("preserve " + rel + ": " + e.Message); }
        }

        static void CopyDir(string src, string dst)
        {
            Directory.CreateDirectory(dst);
            foreach (string f in Directory.GetFiles(src)) File.Copy(f, Path.Combine(dst, Path.GetFileName(f)), true);
            foreach (string d in Directory.GetDirectories(src)) CopyDir(d, Path.Combine(dst, Path.GetFileName(d)));
        }

        public static long DirSize(string dir)
        {
            long n = 0;
            try { foreach (string f in Directory.GetFiles(dir, "*", SearchOption.AllDirectories)) n += new FileInfo(f).Length; } catch { }
            return n;
        }
    }

    // ------------------------------------------------------------------ launcher self-update
    public static class SelfUpdate
    {
        public static string ExePath { get { return Assembly.GetExecutingAssembly().Location; } }

        public static Release Latest(Catalog c, Settings s, out string error)
        {
            Project p = new Project { Id = "_launcher", Name = "Launcher", Repo = c.LauncherRepo, Asset = c.LauncherAsset };
            return Releases.Fetch(p, s, out error);
        }

        public static bool IsNewer(Release r)
        {
            if (r == null) return false;
            Version remote = Util.ParseVersion(r.Tag), local = Util.ParseVersion(Const.Version);
            return remote != null && local != null && remote > local;
        }

        public static bool CanReplace()
        {
            try
            {
                string probe = ExePath + ".probe";
                File.WriteAllText(probe, "x");
                File.Delete(probe);
                return true;
            }
            catch { return false; }
        }

        // Downloads the new exe next to the current one and starts a small script that swaps them once we exit.
        public static void Apply(Release r, Settings s, Job job)
        {
            if (!CanReplace()) throw new IOException("The launcher's folder isn't writable. Move the launcher somewhere you can write to (for example your Documents folder).");
            string cur = ExePath, neu = cur + ".new";
            bool api = !string.IsNullOrEmpty(s.Token) && r.AssetApi != null;
            job.Phase = "Downloading";
            string actual = Net.Download(r.DownloadUrl(api), api ? "application/octet-stream" : "*/*", s.Token, neu, job);
            string expect = Releases.ResolveChecksum(r, s.Token);
            if (expect != null && !Util.SameHash(expect, actual)) { File.Delete(neu); throw new IOException("The launcher update failed its SHA-256 check and was discarded."); }
            job.Phase = "Restarting";
            string script = Path.Combine(Path.GetTempPath(), "cpg-update-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".cmd");
            File.WriteAllText(script, BuildScript(cur, neu), Encoding.Default);
            ProcessStartInfo psi = new ProcessStartInfo("cmd.exe", "/c \"" + script + "\"");
            psi.CreateNoWindow = true;
            psi.UseShellExecute = false;
            psi.WindowStyle = ProcessWindowStyle.Hidden;
            Process.Start(psi);
        }

        public static string BuildScript(string cur, string neu)
        {
            StringBuilder b = new StringBuilder();
            b.AppendLine("@echo off");
            b.AppendLine("set n=0");
            b.AppendLine(":wait");
            b.AppendLine("ping -n 2 127.0.0.1 >nul");
            b.AppendLine("move /y \"" + neu + "\" \"" + cur + "\" >nul 2>&1");
            b.AppendLine("if errorlevel 1 (");
            b.AppendLine("  set /a n+=1");
            b.AppendLine("  if %n% lss 40 goto wait");
            b.AppendLine("  exit /b 1");
            b.AppendLine(")");
            b.AppendLine("start \"\" \"" + cur + "\"");
            b.AppendLine("(goto) 2>nul & del \"%~f0\"");
            return b.ToString();
        }
    }

    // ------------------------------------------------------------------ library (catalog + state + checks)
    public class Entry
    {
        public Project P;
        public Installed Inst;
        public Release Latest;
        public string CheckError;
        public volatile bool Checking;
        public Job Job;
        public string LastError;

        public bool Busy { get { return Job != null && !Job.Finished; } }
        public bool Running { get { return Runner.IsRunning(P.Id); } }
        public bool UpdateAvailable { get { return Releases.NeedsUpdate(Inst, Latest); } }
        public bool CanInstall { get { return Inst == null && Latest != null && !P.ComingSoon; } }
    }

    public class Library
    {
        public Settings S = Settings.Load();
        public State St = State.Load();
        public Catalog Cat = new Catalog();
        public List<Entry> Entries = new List<Entry>();
        public string CatalogSource = "built-in";
        public string CatalogError;
        public bool Loaded;
        public bool CatalogSourceIsOffline { get { return Loaded && CatalogSource != "online"; } }
        public Release LauncherLatest;
        public string LauncherError;
        public event Action Changed;
        readonly object L = new object();

        void Raise() { Action a = Changed; if (a != null) a(); }

        public void LoadCatalog()
        {
            Catalog c = null;
            string err = null, source = "built-in";
            string url = S.EffectiveCatalogUrl;
            string cacheFile = Path.Combine(Paths.Cache, "catalog.json");
            try
            {
                string body = null;
                if (url.StartsWith("file://", StringComparison.OrdinalIgnoreCase)) body = File.ReadAllText(new Uri(url).LocalPath);
                else
                {
                    HttpResult r = Net.GetText(url, "application/json", null, null);
                    if (r.Body != null && r.Status == 200) body = r.Body; else err = r.Error ?? ("HTTP " + r.Status);
                }
                if (body != null)
                {
                    c = Catalog.Parse(body);
                    if (c == null) err = "The project list isn't valid JSON.";
                    else { source = "online"; try { Util.WriteAtomic(cacheFile, body); } catch { } }
                }
            }
            catch (Exception e) { err = e.Message; }
            if (c == null)
            {
                try
                {
                    if (File.Exists(cacheFile)) { c = Catalog.Parse(File.ReadAllText(cacheFile)); if (c != null) source = "saved"; }
                }
                catch { }
            }
            if (c == null) { c = Catalog.Embedded(); source = "built-in"; }
            lock (L)
            {
                Cat = c; CatalogSource = source; CatalogError = source == "online" ? null : err;
                Rebuild();
                Loaded = true;
            }
            Raise();
        }

        void Rebuild()
        {
            List<Entry> old = Entries;
            List<Entry> list = new List<Entry>();
            HashSet<string> ids = new HashSet<string>();
            foreach (Project p in Cat.Projects)
            {
                Entry e = old.FirstOrDefault(x => x.P.Id == p.Id) ?? new Entry();
                e.P = p; e.Inst = St.Get(p.Id);
                list.Add(e); ids.Add(p.Id);
            }
            foreach (Installed i in St.All())
            {
                if (ids.Contains(i.Id)) continue;
                Entry e = old.FirstOrDefault(x => x.P.Id == i.Id) ?? new Entry();
                e.P = new Project { Id = i.Id, Name = i.Name ?? i.Id, Kind = i.Kind ?? "app", Accent = i.Accent ?? "#E5384F", Orphan = true, Tagline = "No longer listed in the catalog" };
                e.Inst = i;
                list.Add(e);
            }
            Entries = list;
        }

        public Entry Find(string id) { return Entries.FirstOrDefault(e => e.P.Id == id); }

        public void CheckAll()
        {
            List<Entry> list = Entries.Where(e => e.P.HasSource && !e.P.Orphan && !(e.P.ComingSoon && e.Inst == null)).ToList();
            List<Thread> ts = new List<Thread>();
            SemaphoreSlim gate = new SemaphoreSlim(3);
            foreach (Entry e in list)
            {
                Entry ee = e;
                Thread t = new Thread(() => { gate.Wait(); try { CheckOne(ee); } finally { gate.Release(); } });
                t.IsBackground = true; t.Start(); ts.Add(t);
            }
            CheckLauncher();
            foreach (Thread t in ts) t.Join(60000);
        }

        public void CheckOne(Entry e)
        {
            e.Checking = true; Raise();
            try
            {
                string err;
                Release r = Releases.Fetch(e.P, S, out err);
                if (r != null) e.Latest = r;
                e.CheckError = err;
            }
            catch (Exception ex) { e.CheckError = ex.Message; Log.Write("check " + e.P.Id + ": " + ex); }
            e.Checking = false;
            Raise();
        }

        public void CheckLauncher()
        {
            try
            {
                string err;
                Release r = SelfUpdate.Latest(Cat, S, out err);
                if (r != null) LauncherLatest = r;
                LauncherError = err;
            }
            catch (Exception ex) { LauncherError = ex.Message; }
            Raise();
        }

        public void Install(Entry e)
        {
            if (e.Busy) return;
            Release r = e.Latest;
            Job job = new Job();
            e.Job = job; e.LastError = null;
            Raise();
            Thread t = new Thread(() =>
            {
                try
                {
                    Installed ni = Installer.Install(e.P, r, S, St, job);
                    e.Inst = ni;
                }
                catch (OperationCanceledException) { e.LastError = null; }
                catch (Exception ex) { e.LastError = ex.Message; Log.Write("install " + e.P.Id + ": " + ex); }
                finally { job.Finished = true; Raise(); }
            });
            t.IsBackground = true; t.Start();
        }

        public void Uninstall(Entry e)
        {
            Installer.Uninstall(e.P, St);
            e.Inst = null;
            if (e.P.Orphan) lock (L) { Rebuild(); }
            Raise();
        }
    }
}
