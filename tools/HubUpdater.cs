// Portable and per-user installed Hub updater. The signed release can update this package, never game directories.
using System;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using System.Xml;

internal static class HubUpdater {
    internal const string Repo = "Breezecaresses/AstralParty-XingShu";
    // Signed identity is stable across repository renames; the URL locator above may change.
    internal const string SignedRepository = "Breezecaresses/Xingshu-hub";
    internal static bool IsUpdateRepository(string repository) { return repository==Repo || repository==SignedRepository; }
    internal const string Releases = "https://github.com/" + Repo + "/releases";
    internal const string OfficialMirrorHost = "astralparty-xingshu.lanxichaxu.cn";
    internal const string OfficialMirrorReleases = "https://" + OfficialMirrorHost + "/xingshu-hub/assets/launcher-runtime/desktop-releases";
    internal static string OfficialLatestUrl() { return OfficialMirrorReleases + "/latest.json"; }
    internal static string OfficialAssetUrl(string tag,string assetName) {
        return OfficialMirrorReleases + "/" + Uri.EscapeDataString(tag) + "/" + Uri.EscapeDataString(assetName);
    }
    internal static string TryOfficialMirrorAssetUrl(string directUrl) {
        string prefix = Releases + "/download/";
        if(String.IsNullOrEmpty(directUrl) || !directUrl.StartsWith(prefix,StringComparison.Ordinal))return null;
        string tail = directUrl.Substring(prefix.Length);
        int slash = tail.IndexOf('/');
        if(slash<=0 || slash>=tail.Length-1 || tail.IndexOf('/',slash+1)>=0)return null;
        string tag = Uri.UnescapeDataString(tail.Substring(0,slash));
        string asset = Uri.UnescapeDataString(tail.Substring(slash+1));
        if(String.IsNullOrEmpty(tag) || String.IsNullOrEmpty(asset))return null;
        return OfficialAssetUrl(tag,asset);
    }
    internal static readonly string[] DomesticMirrors = new[] {
        "https://gh-proxy.com/",
        "https://edgeone.gh-proxy.org/",
        "https://gh-proxy.org/",
        "https://ghfast.top/",
    };
    internal static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = 2000000 };
    // Each parallel response gets its own serializer; instance members are not thread safe.
    internal static Dictionary<string,object> Object(string text) { return new JavaScriptSerializer { MaxJsonLength=2000000 }.Deserialize<Dictionary<string,object>>(text); }
    internal static string S(Dictionary<string,object> o,string k) { return Convert.ToString(o[k]); }
    internal static long N(Dictionary<string,object> o,string k) { return Convert.ToInt64(o[k]); }
    internal static string Hash(string path) { using(var s=File.OpenRead(path)) using(var h=SHA256.Create())return Hex(h.ComputeHash(s)); }
    internal static string Hex(byte[] b) { return BitConverter.ToString(b).Replace("-", "").ToLowerInvariant(); }
    static string Certificate() { using(var s=typeof(HubUpdater).Assembly.GetManifestResourceStream("update-cert"))using(var r=new StreamReader(s))return r.ReadToEnd().Trim(); }

    internal sealed class TransportException : Exception {
        internal readonly int StatusCode;
        internal TransportException(string message, int statusCode, Exception inner) : base(message, inner) { StatusCode = statusCode; }
    }

    internal static bool IsAllowedUpdateHost(string host) {
        if(String.IsNullOrEmpty(host))return false;
        string h=host.ToLowerInvariant();
        return h=="api.github.com" || h=="github.com" || h=="release-assets.githubusercontent.com" || h=="objects.githubusercontent.com"
            || IsDomesticHost(h);
    }

    internal static void ValidateEndpoint(Uri u) {
        if(u.Scheme!="https" || !u.IsDefaultPort || !String.IsNullOrEmpty(u.UserInfo) || !IsAllowedUpdateHost(u.Host))
            throw new TransportException("更新地址不属于受信任的官方或国内加速服务",0,null);
    }

    internal static string ResolveRedirectUrl(Uri current,string location) {
        if(String.IsNullOrEmpty(location))throw new TransportException("更新通道返回无效重定向",0,null);
        Uri next;
        if(!Uri.TryCreate(current,location,out next))throw new TransportException("更新通道返回无效重定向地址",0,null);
        ValidateEndpoint(next);
        return next.AbsoluteUri;
    }

    internal static List<string> CandidateUrls(string directUrl,long assetId,bool preferDomestic) {
        var list=new List<string>();
        bool isGitHubRepo=directUrl!=null && directUrl.StartsWith("https://github.com/"+Repo+"/",StringComparison.Ordinal);
        string officialMirror=TryOfficialMirrorAssetUrl(directUrl);
        if(preferDomestic && officialMirror!=null)list.Add(officialMirror);
        if(preferDomestic && isGitHubRepo) {
            foreach(string mirror in DomesticMirrors)list.Add(mirror+directUrl);
        }
        if(assetId>0)list.Add("https://api.github.com/repos/"+Repo+"/releases/assets/"+assetId);
        if(!String.IsNullOrEmpty(directUrl))list.Add(directUrl);
        if(!preferDomestic && officialMirror!=null)list.Add(officialMirror);
        if(!preferDomestic && isGitHubRepo) {
            foreach(string mirror in DomesticMirrors)list.Add(mirror+directUrl);
        }
        return list.Distinct(StringComparer.Ordinal).ToList();
    }

    internal static List<string> ParseAtomTags(string xml,bool preview,int maxCount) {
        var tags=new List<string>();
        if(String.IsNullOrEmpty(xml))return tags;
        foreach(Match match in Regex.Matches(xml,@"/releases/tag/(v[0-9A-Za-z][0-9A-Za-z.\-]{0,79})")) {
            string tag=match.Groups[1].Value;
            if(!preview && tag.Contains("-"))continue;
            if(!tags.Contains(tag,StringComparer.Ordinal)) {
                tags.Add(tag);
                if(tags.Count>=maxCount)break;
            }
        }
        return tags;
    }

    internal static Dictionary<string,object> Verify(string envelope,string tag) {
        if(envelope.Length>300000)throw new Exception("更新清单过大");
        var e=Object(envelope); byte[] data=Convert.FromBase64String(S(e,"payload")), signature=Convert.FromBase64String(S(e,"signature"));
        using(var cert=new X509Certificate2(Convert.FromBase64String(Certificate())))
        using(var rsa=cert.GetRSAPublicKey()) {
            if(!rsa.VerifyData(data,signature,HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1))throw new Exception("更新清单签名校验失败");
        }
        var m=Object(Encoding.UTF8.GetString(data));
        if(N(m,"schema")!=1 || !IsUpdateRepository(S(m,"repository")) || S(m,"tag")!=tag || !Regex.IsMatch(tag,@"^v[0-9A-Za-z][0-9A-Za-z.\-]{0,79}$") ||
           S(m,"version")!=tag.Substring(1) || N(m,"sequence")<1 || N(m,"sequence")>2100000000 || S(m,"notes").Length>6000)
            throw new Exception("不支持此更新清单");
        foreach(string name in new[]{"desktop","android"}) {
            if(name=="android" && !m.ContainsKey(name))continue;
            var a=(Dictionary<string,object>)m[name];
            string asset=S(a,"asset"), extension=name=="desktop"?".zip":".apk";
            if(!Regex.IsMatch(asset,@"^[A-Za-z0-9_.\-]{1,150}$") || !asset.EndsWith(extension,StringComparison.Ordinal) ||
               !Regex.IsMatch(S(a,"sha256"),"^[0-9a-f]{64}$") || N(a,"size")<1 || N(a,"size")>1024L*1024*1024)
                throw new Exception("更新文件声明无效");
        }
        if(m.ContainsKey("android") && N((Dictionary<string,object>)m["android"],"versionCode")!=N(m,"sequence"))throw new Exception("安卓版本号不一致");
        return m;
    }
    internal static string ManifestName(IEnumerable<string> assets) {
        if(assets.Contains("xingshu-desktop-update.json"))return "xingshu-desktop-update.json";
        return assets.Contains("xingshu-update.json")?"xingshu-update.json":null;
    }
    static TransportException ToTransportException(WebException ex) {
        var resp=ex.Response as HttpWebResponse;
        int code=resp!=null?(int)resp.StatusCode:0;
        string msg=code==403?"更新服务访问受限":code==404?"发布文件不存在":code>0?("更新服务返回 HTTP "+code):ex.Message;
        return new TransportException(msg,code,ex);
    }
    internal const int CheckTimeoutMs=25000;
    const int SourceTimeoutMs=8000;
    static HttpWebRequest UpdateRequest(Uri u,int timeoutMs,int readTimeoutMs,bool immutableAsset=false) {
        ValidateEndpoint(u);
        var request=(HttpWebRequest)WebRequest.Create(u);
        request.AllowAutoRedirect=false;
        request.CachePolicy=new System.Net.Cache.RequestCachePolicy(
            immutableAsset
                ? System.Net.Cache.RequestCacheLevel.BypassCache
                : System.Net.Cache.RequestCacheLevel.NoCacheNoStore);
        request.Timeout=timeoutMs; request.ReadWriteTimeout=readTimeoutMs; request.UserAgent="XingShu-Updater/2";
        // Proxies share a ServicePoint across hosts. Stalled official tunnels must leave room for mirrors.
        request.ServicePoint.ConnectionLimit=Math.Max(32,request.ServicePoint.ConnectionLimit);
        if(u.Host=="api.github.com" || u.AbsolutePath.StartsWith("/https://api.github.com/",StringComparison.Ordinal)) {
            request.Accept=u.AbsolutePath.Contains("/releases/assets/")?"application/octet-stream":"application/vnd.github+json";
            request.Headers["X-GitHub-Api-Version"]="2022-11-28";
        } else request.Accept="*/*";
        return request;
    }
    internal delegate Task<byte[]> MetadataFetcher(string url,long limit,CancellationToken cancellation);
    static async Task<byte[]> FetchOnceAsync(string url,long limit,CancellationToken cancellation) {
        for(int redirects=0;redirects<6;redirects++) {
            var u=new Uri(url);
            var request=UpdateRequest(u,SourceTimeoutMs,SourceTimeoutMs);
            try {
                cancellation.ThrowIfCancellationRequested();
                using(cancellation.Register(request.Abort))
                using(var response=(HttpWebResponse)await request.GetResponseAsync().ConfigureAwait(false)) {
                    if((int)response.StatusCode>=300 && (int)response.StatusCode<400) { url=ResolveRedirectUrl(u,response.Headers["Location"]); continue; }
                    if(response.ContentLength>limit)throw new Exception("更新响应超过大小限制");
                    using(var source=response.GetResponseStream())using(var output=new MemoryStream()) {
                        byte[] b=new byte[65536]; int n; long size=0;
                        while((n=await source.ReadAsync(b,0,b.Length,cancellation).ConfigureAwait(false))>0) { size+=n; if(size>limit)throw new Exception("更新响应超过大小限制"); output.Write(b,0,n); }
                        return output.ToArray();
                    }
                }
            } catch(WebException ex) { cancellation.ThrowIfCancellationRequested(); throw ToTransportException(ex); }
              catch(IOException ex) { throw new TransportException(ex.Message,0,ex); }
              catch(SocketException ex) { throw new TransportException(ex.Message,0,ex); }
        }
        throw new TransportException("更新下载重定向次数过多",0,null);
    }
    sealed class MetadataResponse<T> {
        internal T Value;
        internal string Host,Text;
        internal Exception Error;
    }
    static async Task<MetadataResponse<T>> TryMetadataAsync<T>(string url,long limit,Func<string,T> parse,MetadataFetcher fetch,CancellationToken cancellation) {
        try {
            byte[] data=await fetch(url,limit,cancellation).ConfigureAwait(false);
            cancellation.ThrowIfCancellationRequested();
            string text=Encoding.UTF8.GetString(data);
            return new MetadataResponse<T> { Value=parse(text),Host=new Uri(url).Host,Text=text };
        } catch(Exception ex) { return new MetadataResponse<T> { Error=ex }; }
    }
    static Task<MetadataResponse<T>> FetchFastestAsync<T>(IList<string> candidates,long limit,Func<string,T> parse,MetadataFetcher fetch,CancellationToken budget) {
        return RaceSourcesAsync(candidates,(url,cancellation) => TryMetadataAsync(url,limit,parse,fetch,cancellation),budget);
    }
    static async Task<MetadataResponse<T>> RaceSourcesAsync<T>(IList<string> candidates,Func<string,CancellationToken,Task<MetadataResponse<T>>> attempt,CancellationToken budget) {
        using(var race=CancellationTokenSource.CreateLinkedTokenSource(budget)) {
            race.CancelAfter(SourceTimeoutMs);
            var attempts=candidates.Select(url => attempt(url,race.Token)).ToList();
            Task expired=Task.Delay(Timeout.Infinite,race.Token);
            TransportException last=null;
            bool missing=false;
            try {
                while(attempts.Count>0) {
                    Task completed=await Task.WhenAny(attempts.Cast<Task>().Concat(new[]{expired})).ConfigureAwait(false);
                    if(completed==expired)throw new TransportException(missing?"发布文件不存在":"更新通道响应超时，请检查网络后重试。",missing?404:0,null);
                    var task=(Task<MetadataResponse<T>>)completed;
                    attempts.Remove(task);
                    var response=await task.ConfigureAwait(false);
                    if(response.Error==null)return response;
                    var transport=response.Error as TransportException;
                    if(transport!=null) { last=transport; missing|=transport.StatusCode==404; }
                    else if(response.Error is OperationCanceledException)last=new TransportException("更新通道响应超时，请检查网络后重试。",0,response.Error);
                    else throw response.Error; // Signature/schema failures must never become an older "no update" result.
                }
                // Atom cannot list assets. A missing desktop-only manifest must still try the legacy name,
                // even when another unreachable route timed out after the authoritative 404.
                if(missing)throw new TransportException("发布文件不存在",404,last);
                throw last??new TransportException("无法连接到更新服务",0,null);
            } finally { race.Cancel(); } // Abort losing HTTP requests, including redirects and stalled reads.
        }
    }
    internal static string AssetUrl(Dictionary<string,object> m,string component) {
        var a=(Dictionary<string,object>)m[component];
        return Releases+"/download/"+Uri.EscapeDataString(S(m,"tag"))+"/"+Uri.EscapeDataString(S(a,"asset"));
    }
    static long FindAssetId(object[] assets,string name) {
        if(assets==null || String.IsNullOrEmpty(name))return 0;
        foreach(Dictionary<string,object> a in assets) {
            if(String.Equals(S(a,"name"),name,StringComparison.Ordinal))return Math.Max(0,N(a,"id"));
        }
        return 0;
    }
    static bool IsDomesticHost(string host) {
        if(String.IsNullOrEmpty(host))return false;
        string h=host.ToLowerInvariant();
        return h==OfficialMirrorHost || DomesticMirrors.Any(m => new Uri(m).Host==h);
    }
    static string FormatSourceLabel(string host,bool forCheck) {
        if(!String.IsNullOrEmpty(host) && String.Equals(host,OfficialMirrorHost,StringComparison.OrdinalIgnoreCase))
            return "官方国内镜像 ("+host+")";
        if(IsDomesticHost(host))return "国内加速镜像 ("+host+")";
        return (forCheck?"官方直连 (":"官方源 (")+host+")";
    }
    sealed class ReleaseCandidate {
        internal string Tag,Manifest,Channel="unknown";
        internal object[] Assets;
    }
    // Atom has no prerelease flag. An ambiguous source can notify, but must not auto-install.
    internal static string Channel(Dictionary<string,object> release,string tag) {
        object flag;
        if(!release.TryGetValue("prerelease",out flag) || !(flag is bool))return "unknown";
        if((bool)flag || tag.Contains("-"))return "preview";
        return Regex.IsMatch(tag,@"^v[0-9]+(\.[0-9]+){2,3}$")?"stable":"unknown";
    }
    static List<ReleaseCandidate> ParseReleases(string text,bool preview) {
        try {
            var releases=new JavaScriptSerializer { MaxJsonLength=2000000 }.Deserialize<object[]>(text);
            if(releases==null)throw new Exception("发布列表为空");
            var candidates=new List<ReleaseCandidate>();
            foreach(Dictionary<string,object> release in releases) {
                if(Convert.ToBoolean(release["draft"]) || (!preview && Convert.ToBoolean(release["prerelease"])))continue;
                string tag=S(release,"tag_name");
                if(!Regex.IsMatch(tag,@"^v[0-9A-Za-z][0-9A-Za-z.\-]{0,79}$"))continue;
                if(!preview && Channel(release,tag)=="preview")continue;
                var assets=(object[])release["assets"];
                string name=ManifestName(assets.Cast<Dictionary<string,object>>().Select(a => S(a,"name")));
                if(name!=null && !candidates.Any(c => c.Tag==tag))candidates.Add(new ReleaseCandidate { Tag=tag,Manifest=name,Assets=assets,Channel=Channel(release,tag) });
            }
            return candidates;
        } catch(Exception ex) { throw new TransportException("更新发布列表格式无效",0,ex); }
    }
    static List<ReleaseCandidate> ParseFeed(string text,bool preview) {
        try {
            var settings=new XmlReaderSettings { DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null };
            var feed=new XmlDocument { XmlResolver=null };
            using(var reader=XmlReader.Create(new StringReader(text),settings))feed.Load(reader);
            if(feed.DocumentElement==null || feed.DocumentElement.LocalName!="feed" || feed.DocumentElement.NamespaceURI!="http://www.w3.org/2005/Atom")
                throw new Exception("发布记录格式无效");
            return ParseAtomTags(text,preview,8).Select(tag => new ReleaseCandidate { Tag=tag }).ToList();
        } catch(Exception ex) { throw new TransportException("更新发布记录格式无效",0,ex); }
    }
    sealed class ReleaseCheck {
        internal MetadataResponse<Dictionary<string,object>> Response;
        internal long DesktopAssetId;
        internal Exception Error;
        internal string Channel;
    }
    static async Task<ReleaseCheck> CheckReleaseAsync(ReleaseCandidate candidate,MetadataFetcher fetch,SemaphoreSlim parallel,CancellationToken budget) {
        bool entered=false;
        try {
            await parallel.WaitAsync(budget).ConfigureAwait(false);
            entered=true;
            foreach(string name in candidate.Manifest!=null?new[]{candidate.Manifest}:new[]{"xingshu-desktop-update.json","xingshu-update.json"}) {
                string url=Releases+"/download/"+Uri.EscapeDataString(candidate.Tag)+"/"+name;
                try {
                    var response=await FetchFastestAsync(CandidateUrls(url,FindAssetId(candidate.Assets,name),true),300000,
                        text => Verify(text,candidate.Tag),fetch,budget).ConfigureAwait(false);
                    return new ReleaseCheck { Response=response,Channel=candidate.Channel,DesktopAssetId=FindAssetId(candidate.Assets,S((Dictionary<string,object>)response.Value["desktop"],"asset")) };
                } catch(TransportException ex) { if(candidate.Manifest!=null || ex.StatusCode!=404)throw; }
            }
            return new ReleaseCheck(); // Atom can include releases without an update manifest.
        } catch(OperationCanceledException ex) { return new ReleaseCheck { Error=new TransportException("检查更新超时，请检查网络后重试。",0,ex) }; }
          catch(Exception ex) { return new ReleaseCheck { Error=ex }; }
        finally { if(entered)parallel.Release(); }
    }
    sealed class CheckResult {
        internal Dictionary<string,object> Result;
        internal long DesktopAssetId;
        internal bool Domestic;
    }
    internal static Dictionary<string,object> Check(long current,bool preview) {
        long bestDesktopAssetId=0;
        bool usedDomesticMirror=false;
        return CheckInternal(current,preview,out bestDesktopAssetId,out usedDomesticMirror);
    }
    // The injected transport lets regression tests reproduce slow/offline routes without using the network.
    internal static Dictionary<string,object> Check(long current,bool preview,MetadataFetcher fetch,int timeoutMs) {
        return CheckAsync(current,preview,fetch,timeoutMs).GetAwaiter().GetResult().Result;
    }
    static Dictionary<string,object> CheckInternal(long current,bool preview,out long bestDesktopAssetId,out bool usedDomesticMirror) {
        var check=CheckAsync(current,preview,FetchOnceAsync,CheckTimeoutMs).GetAwaiter().GetResult();
        bestDesktopAssetId=check.DesktopAssetId; usedDomesticMirror=check.Domestic;
        return check.Result;
    }
    static async Task<CheckResult> TryOfficialMirrorCheckAsync(long current,bool preview,MetadataFetcher fetch,CancellationToken budget) {
        MetadataResponse<string> rawResp;
        try {
            rawResp=await FetchFastestAsync(new[]{OfficialLatestUrl()},350000,text => text,fetch,budget).ConfigureAwait(false);
        } catch(TransportException) {
            if(budget.IsCancellationRequested)throw new TransportException("更新通道响应超时，请检查网络后重试。",0,null);
            return null;
        } catch(OperationCanceledException ex) {
            if(budget.IsCancellationRequested)throw new TransportException("更新通道响应超时，请检查网络后重试。",0,ex);
            return null;
        } catch(Exception) {
            return null;
        }

        Dictionary<string,object> wrapper;
        string tag;
        bool prerelease=false;
        string envelopeJson;
        try {
            wrapper=Object(rawResp.Text);
            if(wrapper==null || !wrapper.ContainsKey("tag") || !wrapper.ContainsKey("envelope"))return null;
            tag=S(wrapper,"tag");
            if(wrapper.ContainsKey("prerelease") && wrapper["prerelease"]!=null)prerelease=Convert.ToBoolean(wrapper["prerelease"]);
            if(!preview && (prerelease || Channel(wrapper,tag)=="preview"))return null;
            var envelopeObj=wrapper["envelope"];
            envelopeJson=envelopeObj is string ? (string)envelopeObj : new JavaScriptSerializer { MaxJsonLength=2000000 }.Serialize(envelopeObj);
        } catch(Exception) {
            return null;
        }

        // Verification failures are fatal and must never silently fall back to an older GitHub release.
        var manifest=Verify(envelopeJson,tag);
        bool avail=N(manifest,"sequence")>current;
        var result=new Dictionary<string,object> {
            {"channel",Channel(wrapper,tag)}, {"available",avail}, {"currentSequence",current},
            {"release",manifest}, {"envelope",envelopeJson}, {"releaseUrl",Releases+"/tag/"+Uri.EscapeDataString(S(manifest,"tag"))},
            {"downloadSource",FormatSourceLabel(OfficialMirrorHost,true)},
            {"checkWarning",null},
            {"message",avail?"发现可校验的新版本。":"没有比当前版本更新的可校验发布。"}
        };
        return new CheckResult { Result=result,DesktopAssetId=0,Domestic=true };
    }
    static async Task<CheckResult> CheckAsync(long current,bool preview,MetadataFetcher fetch,int timeoutMs) {
      using(var deadline=new CancellationTokenSource(timeoutMs))
      using(var parallel=new SemaphoreSlim(4)) {
        var mirrorHit=await TryOfficialMirrorCheckAsync(current,preview,fetch,deadline.Token).ConfigureAwait(false);
        if(mirrorHit!=null)return mirrorHit;

        MetadataResponse<List<ReleaseCandidate>> discovery=null;
        string api="https://api.github.com/repos/"+Repo+"/releases?per_page=30";
        try {
            // Query the same release list through official and allowlisted domestic routes immediately.
            var urls=new[]{api}.Concat(DomesticMirrors.Select(m => m+api)).ToList();
            discovery=await FetchFastestAsync(urls,1800000,text => ParseReleases(text,preview),fetch,deadline.Token).ConfigureAwait(false);
        } catch(TransportException) {}
        if(discovery==null) {
            discovery=await FetchFastestAsync(CandidateUrls("https://github.com/"+Repo+"/releases.atom",0,true),600000,
                text => ParseFeed(text,preview),fetch,deadline.Token).ConfigureAwait(false);
        }
        // Fetch independent historical manifests concurrently, still select the greatest SIGNED sequence.
        // Never assume that API order, Atom order, or a version tag is a trustworthy update sequence.
        var checks=await Task.WhenAll(discovery.Value.Select(c => CheckReleaseAsync(c,fetch,parallel,deadline.Token))).ConfigureAwait(false);
        foreach(var check in checks)if(check.Error!=null && !(check.Error is TransportException))throw check.Error;
        var best=checks.Where(c => c.Response!=null).OrderByDescending(c => N(c.Response.Value,"sequence")).FirstOrDefault();
        bool incomplete=checks.Any(c => c.Error!=null);
        if(best==null && incomplete)throw checks.First(c => c.Error!=null).Error;
        var manifest=best==null?null:best.Response.Value;
        string usedHost=best==null?discovery.Host:best.Response.Host;
        bool domestic=IsDomesticHost(usedHost);
        string sourceLabel=FormatSourceLabel(usedHost,true);
        var result=new Dictionary<string,object> {
            {"channel",best==null?"unknown":best.Channel}, {"available",manifest!=null && N(manifest,"sequence")>current}, {"currentSequence",current},
            {"release",manifest}, {"envelope",best==null?null:best.Response.Text}, {"releaseUrl",manifest==null?Releases:Releases+"/tag/"+Uri.EscapeDataString(S(manifest,"tag"))},
            {"downloadSource",sourceLabel},
            {"checkWarning",incomplete?"部分发布信息未读取完成，暂不能确认是否还有更新版本，请稍后重试。":null},
            {"message",manifest==null?"当前发布尚未提供签名更新清单，可打开官方发布页手动下载。":N(manifest,"sequence")>current?"发现可校验的新版本。":incomplete?"已校验部分发布，检查尚未完成。":"没有比当前版本更新的可校验发布。"}
        };
        return new CheckResult { Result=result,DesktopAssetId=best==null?0:best.DesktopAssetId,Domestic=domestic };
      }
    }
    const int DownloadProbeBytes=1024*1024;
    const int DownloadSampleMs=2000;
    const int DownloadSelectionGraceMs=600;
    internal sealed class DownloadSource {
        internal string Url,ResolvedUrl;
        internal bool Ranges;
        internal double BytesPerSecond;
        internal long Downloaded;
        internal bool Failed;
    }
    internal delegate Task<DownloadSource> DownloadProber(string url,long size,CancellationToken cancellation);
    internal delegate void PackageDownloader(string url,string destination,long size,string hash);
    internal delegate Task<byte[]> RangeDownloader(string url,long offset,int count,long size,CancellationToken cancellation);
    internal static void ValidateDownloadProbe(int status,long length,string contentRange,long size) {
        if(status==206) {
            string expected="bytes 0-"+(Math.Min(size,DownloadProbeBytes)-1)+"/"+size;
            if(contentRange!=expected || (length>=0 && length!=Math.Min(size,DownloadProbeBytes)))
                throw new TransportException("下载通道返回的文件范围不符",0,null);
        } else if(status!=200 || (length>=0 && length!=size)) {
            throw new TransportException("下载通道返回的文件大小不符",0,null);
        }
    }
    static async Task<DownloadSource> ProbeDownloadAsync(string url,long size,CancellationToken cancellation) {
        string original=url;
        for(int redirects=0;redirects<6;redirects++) {
            var u=new Uri(url); var request=UpdateRequest(u,SourceTimeoutMs,SourceTimeoutMs,true);
            request.AddRange(0,Math.Min(size,DownloadProbeBytes)-1);
            try {
                cancellation.ThrowIfCancellationRequested();
                using(cancellation.Register(request.Abort))
                using(var response=(HttpWebResponse)await request.GetResponseAsync().ConfigureAwait(false)) {
                    if((int)response.StatusCode>=300 && (int)response.StatusCode<400) { url=ResolveRedirectUrl(u,response.Headers["Location"]); continue; }
                    ValidateDownloadProbe((int)response.StatusCode,response.ContentLength,response.Headers["Content-Range"],size);
                    long total=0; bool sampled=false;
                    var timer=Stopwatch.StartNew();
                    using(var sample=CancellationTokenSource.CreateLinkedTokenSource(cancellation))
                    using(sample.Token.Register(request.Abort))
                    using(var source=response.GetResponseStream()) {
                        sample.CancelAfter(DownloadSampleMs);
                        byte[] buffer=new byte[65536]; long target=Math.Min(size,DownloadProbeBytes);
                        try {
                            int n;
                            while(total<target && (n=await source.ReadAsync(buffer,0,(int)Math.Min(buffer.Length,target-total),sample.Token).ConfigureAwait(false))>0)total+=n;
                        } catch(Exception) {
                            if(sample.IsCancellationRequested && !cancellation.IsCancellationRequested)sampled=true;
                            else throw;
                        }
                        if((!sampled && total!=target) || total<Math.Min(size,32768))throw new TransportException("下载通道未返回有效测速数据",0,null);
                        request.Abort(); // Never drain a full file when a server ignores Range.
                    }
                    return new DownloadSource { Url=original,ResolvedUrl=u.AbsoluteUri,Ranges=(int)response.StatusCode==206,
                        BytesPerSecond=total*1000.0/Math.Max(1,timer.ElapsedMilliseconds) };
                }
            } catch(WebException ex) { cancellation.ThrowIfCancellationRequested(); throw ToTransportException(ex); }
              catch(IOException ex) { throw new TransportException(ex.Message,0,ex); }
              catch(SocketException ex) { throw new TransportException(ex.Message,0,ex); }
        }
        throw new TransportException("更新下载重定向次数过多",0,null);
    }
    static async Task<MetadataResponse<DownloadSource>> TryProbeDownloadAsync(string url,long size,DownloadProber probe,CancellationToken cancellation) {
        try {
            var source=await probe(url,size,cancellation).ConfigureAwait(false);
            cancellation.ThrowIfCancellationRequested();
            if(source==null || source.BytesPerSecond<=0)throw new TransportException("下载通道测速失败",0,null);
            source.Url=url;
            return new MetadataResponse<DownloadSource> { Value=source,Host=new Uri(url).Host };
        } catch(Exception ex) { return new MetadataResponse<DownloadSource> { Error=ex }; }
    }
    static async Task<List<DownloadSource>> SelectDownloadSourcesAsync(IList<string> urls,long size,DownloadProber probe) {
        using(var budget=new CancellationTokenSource(SourceTimeoutMs)) {
            var pending=urls.Select(url => TryProbeDownloadAsync(url,size,probe,budget.Token)).ToList();
            Task expired=Task.Delay(Timeout.Infinite,budget.Token),grace=null;
            var sources=new List<DownloadSource>(); TransportException last=null;
            try {
                while(pending.Count>0) {
                    var waits=pending.Cast<Task>().Concat(new[]{expired});
                    if(grace!=null)waits=waits.Concat(new[]{grace});
                    Task completed=await Task.WhenAny(waits).ConfigureAwait(false);
                    if(completed==expired || completed==grace)break;
                    var task=(Task<MetadataResponse<DownloadSource>>)completed; pending.Remove(task);
                    var response=await task.ConfigureAwait(false);
                    if(response.Error==null) {
                        sources.Add(response.Value);
                        if(grace==null)grace=Task.Delay(DownloadSelectionGraceMs,budget.Token);
                    } else if(response.Error is TransportException)last=(TransportException)response.Error;
                    else if(!(response.Error is OperationCanceledException))throw response.Error;
                }
                if(sources.Count==0)throw last??new TransportException("下载通道响应超时，请重试",0,null);
                return sources.OrderByDescending(s => s.BytesPerSecond).ToList();
            } finally { budget.Cancel(); }
        }
    }
    internal static void ValidateDownloadRange(int status,long length,string contentRange,long offset,int count,long size) {
        if(status!=206 || contentRange!="bytes "+offset+"-"+(offset+count-1)+"/"+size || (length>=0 && length!=count))
            throw new TransportException("下载通道未返回所需的文件分段",status,null);
    }
    static async Task<byte[]> DownloadRangeAsync(string url,long offset,int count,long size,CancellationToken cancellation) {
        using(var deadline=CancellationTokenSource.CreateLinkedTokenSource(cancellation)) {
            deadline.CancelAfter(30000);
            for(int redirects=0;redirects<6;redirects++) {
                var u=new Uri(url);var request=UpdateRequest(u,SourceTimeoutMs,10000,true);
                request.AddRange(offset,offset+count-1);
                try {
                    deadline.Token.ThrowIfCancellationRequested();
                    using(var progress=CancellationTokenSource.CreateLinkedTokenSource(deadline.Token)) {
                    progress.CancelAfter(SourceTimeoutMs);
                    using(progress.Token.Register(request.Abort))
                    using(var response=(HttpWebResponse)await request.GetResponseAsync().ConfigureAwait(false)) {
                        if((int)response.StatusCode>=300 && (int)response.StatusCode<400) {url=ResolveRedirectUrl(u,response.Headers["Location"]);continue;}
                        ValidateDownloadRange((int)response.StatusCode,response.ContentLength,response.Headers["Content-Range"],offset,count,size);
                        using(var stream=response.GetResponseStream()) {
                            var bytes=new byte[count];int read=0,n;
                            while(read<count) {
                                progress.CancelAfter(SourceTimeoutMs);
                                n=await stream.ReadAsync(bytes,read,count-read,progress.Token).ConfigureAwait(false);
                                if(n==0)break;
                                read+=n;
                            }
                            if(read!=count)throw new TransportException("更新分段传输中断",0,null);
                            return bytes;
                        }
                    }
                    }
                } catch(WebException ex) {cancellation.ThrowIfCancellationRequested();throw ToTransportException(ex);}
                  catch(IOException ex) {throw new TransportException(ex.Message,0,ex);}
                  catch(OperationCanceledException ex) {cancellation.ThrowIfCancellationRequested();throw new TransportException("更新分段传输超时",0,ex);}
            }
        }
        throw new TransportException("更新下载重定向次数过多",0,null);
    }
    // One helper process handles one transfer. Probes and failed ranges do not count.
    static bool reportTransfer;
    static readonly object ProgressGate=new object();
    static readonly Stopwatch TransferClock=new Stopwatch();
    static long received,lastReport;
    internal static void Transfer(long total,long bytes,bool reset,bool verifying) {
        if(!reportTransfer)return;
        lock(ProgressGate) {
            if(reset) { received=0; lastReport=-250; TransferClock.Restart(); }
            received+=bytes;
            long elapsed=TransferClock.ElapsedMilliseconds;
            if(!verifying && received!=total && elapsed-lastReport<250)return;
            lastReport=elapsed;
            long speed=elapsed>0 && !verifying ? received*1000/elapsed : 0;
            Print(new { progress=new { downloaded=received,total=total,bytesPerSecond=speed,verifying=verifying } });
        }
    }

    internal static async Task<string> DownloadParallelAsync(IList<DownloadSource> sources,string destination,long size,string hash,RangeDownloader download) {
        Transfer(size,0,true,false);
        string partial=destination+".partial-"+Guid.NewGuid().ToString("N");
        var gate=new object();long next=0;Exception failure=null;
        using(var stop=new CancellationTokenSource()) {
            try {
                using(var file=new FileStream(partial,FileMode.CreateNew,FileAccess.Write,FileShare.ReadWrite))file.SetLength(size);
                var workers=Enumerable.Range(0,4).Select(async worker => {
                    try {
                        using(var file=new FileStream(partial,FileMode.Open,FileAccess.Write,FileShare.ReadWrite,65536,true)) {
                            while(true) {
                                long offset;int count;
                                lock(gate) {
                                    if(next>=size)return;
                                    var available=sources.Where(s => !s.Failed).OrderByDescending(s => s.BytesPerSecond).FirstOrDefault();
                                    if(available==null)throw new TransportException("分段下载通道暂不可用",0,null);
                                    // Cache-hot prefixes can overstate speed. Start with <=1 MiB chunks;
                                    // grow only after real completed ranges confirm sustained throughput.
                                    long limit=available.Downloaded>=4194304?4194304:1048576;
                                    long chunk=(long)Math.Max(262144,Math.Min(limit,available.BytesPerSecond*4));
                                    chunk=Math.Min(chunk,Math.Max(262144,(size+3)/4));
                                    offset=next;count=(int)Math.Min(chunk,size-next);next+=count;
                                }
                                var tried=new HashSet<string>(StringComparer.Ordinal);int round=0;
                                while(true) {
                                    stop.Token.ThrowIfCancellationRequested();DownloadSource source;
                                    lock(gate)source=sources.Where(s => !s.Failed && !tried.Contains(s.Url)).OrderByDescending(s => s.BytesPerSecond).FirstOrDefault();
                                    if(source==null) {
                                        bool retry;lock(gate)retry=round==0 && sources.Any(s => !s.Failed);
                                        if(!retry)throw new TransportException("更新分段无法从可用通道完成",0,null);
                                        round++;tried.Clear();await Task.Delay(150,stop.Token).ConfigureAwait(false);continue;
                                    }
                                    tried.Add(source.Url);var timer=Stopwatch.StartNew();byte[] bytes=null;
                                    try { bytes=await download(source.ResolvedUrl??source.Url,offset,count,size,stop.Token).ConfigureAwait(false); }
                                    catch(TransportException ex) {
                                        lock(gate) {
                                            source.BytesPerSecond*=0.25;
                                            // One reset must not permanently eliminate the sole usable source.
                                            source.Failed=ex.StatusCode==200 || ex.StatusCode==206 || ex.StatusCode==403 || ex.StatusCode==404 || ex.StatusCode==416;
                                        }
                                    }
                                    if(bytes==null)continue;
                                    if(bytes.Length!=count)throw new Exception("更新分段大小不符");
                                    file.Position=offset;await file.WriteAsync(bytes,0,bytes.Length,stop.Token).ConfigureAwait(false);
                                    lock(gate) {
                                        source.Downloaded+=count;
                                        Transfer(size,count,false,false);
                                        source.BytesPerSecond=source.BytesPerSecond*0.25+(count*1000.0/Math.Max(1,timer.ElapsedMilliseconds))*0.75;
                                    }
                                    break;
                                }
                            }
                        }
                    } catch(Exception ex) {lock(gate)if(failure==null)failure=ex;stop.Cancel();throw;}
                }).ToArray();
                try { await Task.WhenAll(workers).ConfigureAwait(false); }
                catch(Exception) { throw failure??new TransportException("分段下载未完成",0,null); }
                using(var file=new FileStream(partial,FileMode.Open,FileAccess.Write))file.Flush(true);
                if(Hash(partial)!=hash)throw new Exception("更新文件 SHA256 校验失败");
                if(File.Exists(destination))File.Delete(destination);
                File.Move(partial,destination);
                return new Uri(sources.OrderByDescending(s => s.Downloaded).First().Url).Host;
            } finally { if(File.Exists(partial))File.Delete(partial); }
        }
    }
    static void DownloadOnce(string url,string destination,long size,string hash) {
        for(int redirects=0;redirects<6;redirects++) {
            var u=new Uri(url); var req=UpdateRequest(u,SourceTimeoutMs,60000,true);
            try {
                using(var response=(HttpWebResponse)req.GetResponse()) {
                    if((int)response.StatusCode>=300&&(int)response.StatusCode<400) { url=ResolveRedirectUrl(u,response.Headers["Location"]); continue; }
                    if(response.ContentLength>=0&&response.ContentLength!=size)throw new TransportException("更新文件大小不符",0,null);
                    try {
                        using(var source=response.GetResponseStream())using(var target=new FileStream(destination,FileMode.CreateNew,FileAccess.Write)) {
                            Transfer(size,0,true,false);
                            byte[] b=new byte[65536]; long total=0; int n;
                            while((n=source.Read(b,0,b.Length))>0) { total+=n; if(total>size)throw new TransportException("更新文件超出声明大小",0,null); target.Write(b,0,n); Transfer(size,n,false,false); }
                            target.Flush(true); if(total!=size)throw new TransportException("下载未完成，请重试",0,null);
                        }
                        if(Hash(destination)!=hash)throw new Exception("更新文件 SHA256 校验失败"); return;
                    } catch { if(File.Exists(destination))File.Delete(destination); throw; }
                }
            } catch(WebException ex) { throw ToTransportException(ex); }
              catch(IOException ex) { throw new TransportException(ex.Message,0,ex); }
              catch(SocketException ex) { throw new TransportException(ex.Message,0,ex); }
        }
        throw new TransportException("更新下载重定向次数过多",0,null);
    }
    static string DownloadWithFallback(IList<string> candidates,string destination,long size,string hash) {
        // Prefer our first-party China mirror alone first so healthy domestic updates never touch flaky third-party proxies.
        var officialOnly=candidates.Where(u => {
            Uri uri;
            return Uri.TryCreate(u,UriKind.Absolute,out uri)
                && String.Equals(uri.Host,OfficialMirrorHost,StringComparison.OrdinalIgnoreCase);
        }).ToList();
        List<DownloadSource> sources=null;
        if(officialOnly.Count>0) {
            try { sources=SelectDownloadSourcesAsync(officialOnly,size,ProbeDownloadAsync).GetAwaiter().GetResult(); }
            catch(TransportException) { sources=null; }
        }
        if(sources==null || sources.Count==0) {
            sources=SelectDownloadSourcesAsync(candidates,size,ProbeDownloadAsync).GetAwaiter().GetResult();
        }
        var ranged=sources.Where(s => s.Ranges).ToList();
        if(ShouldDownloadParallel(sources,size)) {
            try { return DownloadParallelAsync(ranged,destination,size,hash,DownloadRangeAsync).GetAwaiter().GetResult(); }
            catch(TransportException) {} // Servers can change Range support; retain a streaming fallback.
        }
        return DownloadStreamingFallback(candidates,destination,size,hash,ProbeDownloadAsync,DownloadOnce,sources);
    }
    internal static bool ShouldDownloadParallel(IList<DownloadSource> sources,long size) {
        var ranged=sources.Where(s => s.Ranges).ToList();
        return size>=4L*1024*1024 && ranged.Count>0 && ranged.Max(s => s.BytesPerSecond)*4>sources.Max(s => s.BytesPerSecond);
    }
    internal static string DownloadWithFallback(IList<string> candidates,string destination,long size,string hash,DownloadProber probe,PackageDownloader download) {
        return DownloadStreamingFallback(candidates,destination,size,hash,probe,download,null);
    }
    static string DownloadStreamingFallback(IList<string> candidates,string destination,long size,string hash,DownloadProber probe,PackageDownloader download,IList<DownloadSource> measured) {
        TransportException last=null;
        var remaining=candidates.Distinct(StringComparer.Ordinal).ToList();
        while(remaining.Count>0) {
            if(measured==null || !measured.Any(s => remaining.Contains(s.Url)))
                measured=SelectDownloadSourcesAsync(remaining,size,probe).GetAwaiter().GetResult();
            var source=measured.Where(s => remaining.Contains(s.Url)).OrderByDescending(s => s.BytesPerSecond).First();
            remaining.Remove(source.Url);
            try {
                if(File.Exists(destination))File.Delete(destination);
                download(source.Url,destination,size,hash);
                return new Uri(source.Url).Host;
            } catch(TransportException ex) {
                last=ex;
            }
        }
        throw last??new TransportException("下载更新包失败，请重试或前往官方发布页手动下载",0,null);
    }
    internal static string SafeRelative(string value) {
        if(value.IndexOf('\\')>=0 || value.StartsWith("/") || value.Length>220)throw new Exception("更新包路径无效");
        var parts=value.Split('/');
        foreach(string part in parts) if(part.Length==0 || part=="." || part==".." || part.EndsWith(".") || part.EndsWith(" ") ||
            part.IndexOfAny(Path.GetInvalidFileNameChars())>=0 || Regex.IsMatch(part,@"^(CON|PRN|AUX|NUL|COM[0-9]|LPT[0-9])(\.|$)",RegexOptions.IgnoreCase))throw new Exception("更新包包含不安全路径");
        return String.Join(Path.DirectorySeparatorChar.ToString(),parts);
    }
    static void NoLinks(string path) {
        for(var p=new DirectoryInfo(Path.GetDirectoryName(Path.GetFullPath(path)));p!=null;p=p.Parent)
            if(p.Exists&&(p.Attributes&FileAttributes.ReparsePoint)!=0)throw new Exception("更新目录包含链接，请移到普通文件夹后更新");
        if(File.Exists(path)&&(File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)throw new Exception("更新文件不能是链接");
    }
    static bool PortableFile(string relative) {
        return relative=="Hub/xingshu-hub.exe" || relative.StartsWith("Android/",StringComparison.Ordinal)
            || relative.StartsWith("Runtime/",StringComparison.Ordinal) || relative=="星枢安装助手.exe"
            || (!relative.Contains("/") && (relative.EndsWith(".txt") || relative.EndsWith(".md") || relative=="release.json"));
    }

    // release.json is inside the signed and hash-checked ZIP. Never infer support from a version number.
    internal static bool UsesReceipt(string stage) {
        var release=Object(File.ReadAllText(Path.Combine(stage,"release.json")));
        if(!release.ContainsKey("HubUpdateProtocol"))return false;
        if(N(release,"HubUpdateProtocol")!=1)throw new StaleUpdate("此更新需要新版安装程序，请使用官方完整安装包。");
        return true;
    }
    internal static Dictionary<string,string> Extract(string archive,string stage,Dictionary<string,object> manifest) {
        var asset=(Dictionary<string,object>)manifest["desktop"];
        if(new FileInfo(archive).Length!=N(asset,"size") || Hash(archive)!=S(asset,"sha256"))throw new Exception("更新包校验失败");
        var files=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase); string top=null; long total=0;
        using(var zip=ZipFile.OpenRead(archive)) {
            if(zip.Entries.Count>10000)throw new Exception("更新包文件过多");
            long expanded=zip.Entries.Sum(e => e.Length);
            if(expanded>1500L*1024*1024)throw new Exception("更新包解压大小超限");
            RequireSpace(stage,expanded);
            foreach(var e in zip.Entries) {
                string name=e.FullName; if(name.EndsWith("/"))continue;
                if(((e.ExternalAttributes>>16)&0xf000)==0xa000 || (e.ExternalAttributes&0x400)!=0)throw new Exception("更新包包含文件链接");
                SafeRelative(name); int slash=name.IndexOf('/'); if(slash<1)throw new Exception("更新包缺少顶层目录");
                if(top==null)top=name.Substring(0,slash);
                if(!top.StartsWith("XingShu_",StringComparison.Ordinal) || name.Substring(0,slash)!=top)throw new Exception("更新包目录结构不符");
                string relative=name.Substring(slash+1), safe=SafeRelative(relative);
                if(!PortableFile(relative) || files.ContainsKey(relative))throw new Exception("更新包含重复文件或不支持的文件："+relative);
                total+=e.Length; if(total>1500L*1024*1024)throw new Exception("更新包解压大小超限");
                string target=Path.Combine(stage,safe); NoLinks(target); Directory.CreateDirectory(Path.GetDirectoryName(target));
                using(var source=e.Open())using(var output=new FileStream(target,FileMode.CreateNew,FileAccess.Write))source.CopyTo(output);
                if(new FileInfo(target).Length!=e.Length)throw new Exception("更新包文件不完整"); files.Add(relative,Hash(target));
            }
        }
        if(!files.ContainsKey("Hub/xingshu-hub.exe") || !files.ContainsKey("release.json"))throw new Exception("不是完整的电脑版更新包");
        var release=Object(File.ReadAllText(Path.Combine(stage,"release.json")));
        if(S(release,"Version")!=S(manifest,"version") || S(release,"HubSha256")!=files["Hub/xingshu-hub.exe"])throw new Exception("Hub 版本或指纹与更新包不符");
        if(release.ContainsKey("LocalWorktreeCandidate")&&Convert.ToBoolean(release["LocalWorktreeCandidate"]))throw new Exception("本地候选不能作为在线更新包");
        return files;
    }
    // The signed ZIP is the only update source for both layouts. Never run a separate setup EXE.
    internal static void ApplyDesktop(string root,string stage,Dictionary<string,string> files,string backup,bool installed,int failAt,Action confirm=null) {
        NoLinks(Path.Combine(backup,"before.json"));
        if(installed) {
            if(!File.Exists(Path.Combine(root,"xingshu-hub.exe")))throw new Exception("未找到要更新的启动器");
            // Keep the NSIS uninstaller, shortcuts, settings and all other installation files intact.
            files=new Dictionary<string,string> { {"xingshu-hub.exe",files["Hub/xingshu-hub.exe"]} };
            stage=Path.Combine(stage,"Hub");
        }
        Apply(root,stage,files,backup,failAt,confirm,installed);
    }

    const string UninstallKey=@"Software\Microsoft\Windows\CurrentVersion\Uninstall\XingShu Hub";
    static bool IsInstalledHere(Microsoft.Win32.RegistryKey key,string root) {
        string location=key==null ? null : key.GetValue("InstallLocation") as string;
        return !String.IsNullOrWhiteSpace(location)
            && String.Equals(Path.GetFullPath(location.Trim().Trim('"')).TrimEnd('\\'),Path.GetFullPath(root).TrimEnd('\\'),StringComparison.OrdinalIgnoreCase)
            && File.Exists(Path.Combine(root,"uninstall.exe"));
    }

    static void UpdateDisplayVersion(string root,string version) {
        // A metadata write failure must never prevent the verified Hub from restarting.
        try {
            using(var key=Microsoft.Win32.Registry.CurrentUser.OpenSubKey(UninstallKey,true)) {
                if(IsInstalledHere(key,root))key.SetValue("DisplayVersion",version);
            }
        } catch(Exception ex) { Trace.TraceWarning(ex.Message); }
    }

    sealed class UpdateJournal {
        public string Root {get;set;}
        public string Backup {get;set;}
        public string PreviousVersion {get;set;}
        public string TargetVersion {get;set;}
        public bool Installed {get;set;}
        public string UninstallerHash {get;set;}
        public Dictionary<string,string> Before {get;set;}
        public Dictionary<string,string> After {get;set;}
        public UpdateJournal() {}
    }

    static string Pending(string root) { return Path.Combine(root,".xingshu-updates","pending.bin"); }
    static string HubName(bool installed) { return installed?"xingshu-hub.exe":"Hub/xingshu-hub.exe"; }

    static void ReplaceChecked(string temp,string target,string expected) {
        // Windows can briefly map the EXE or scan it with AV before a duplicate launch reaches its startup guard.
        for(int attempt=0;;attempt++) {
            NoLinks(target);
            try {
                string actual=File.Exists(target)?Hash(target):null;
                if(actual!=expected)throw new IOException("替换期间文件发生变化："+Path.GetFileName(target));
                if(actual==null)File.Move(temp,target); else File.Replace(temp,target,null);
                return;
            } catch(Exception ex) {
                int code=ex.HResult&65535;
                // ReplaceFile can also report ERROR_UNABLE_TO_REMOVE_REPLACED (1175).
                // Recheck the target hash on every retry. Never retry a partial rename.
                if(attempt>=8 || (code!=32 && code!=33 && code!=5 && code!=1175) || !File.Exists(temp))throw;
                Thread.Sleep(200);
            }
        }
    }

    static void CopyDurable(string source,string destination,string expected) {
        using(var input=File.OpenRead(source))
        using(var output=new FileStream(destination,FileMode.CreateNew,FileAccess.Write,FileShare.None)) {
            input.CopyTo(output);
            output.Flush(true);
        }
        if(Hash(destination)!=expected)throw new IOException("复制文件校验失败："+Path.GetFileName(destination));
    }

    static string PendingCopy(string root) { return Path.Combine(root,".xingshu-updates","pending-copy.bin"); }

    static void WriteRecord(string path,byte[] bytes) {
        NoLinks(path);
        string temp=path+"."+Guid.NewGuid().ToString("N");
        try {
            using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)) {
                output.Write(bytes,0,bytes.Length);
                output.Flush(true);
            }
            File.Move(temp,path);
        } finally { if(File.Exists(temp))File.Delete(temp); }
    }

    static void DropCopy(string root) {
        try {
            var path=PendingCopy(root);
            NoLinks(path);
            File.Delete(path);
        } catch(Exception ex) { Trace.TraceWarning(ex.Message); }
    }

    static byte[] SaveJournal(UpdateJournal journal) {
        var path=Pending(journal.Root);
        NoLinks(path);
        if(File.Exists(path))throw new IOException("还有一次更新待恢复。");
        // Publish the primary last. A stray copy without a primary never initiates recovery.
        var bytes=ProtectedData.Protect(Encoding.UTF8.GetBytes(Json.Serialize(journal)),null,DataProtectionScope.CurrentUser);
        DropCopy(journal.Root);
        WriteRecord(PendingCopy(journal.Root),bytes);
        WriteRecord(path,bytes);
        return bytes;
    }

    static byte[] Digest(byte[] bytes) {
        using(var sha=SHA256.Create())return sha.ComputeHash(bytes);
    }

    static void MarkCompleted(string backup) {
        try { File.WriteAllText(Path.Combine(backup,"completed.txt"),DateTime.UtcNow.ToString("o")); }
        catch(Exception ex) { Trace.TraceWarning(ex.Message); }
    }

    // A verified startup is independent of the final rename. Bind the proof to the
    // exact encrypted journal, including the package, layout and unique backup ID.
    static void CommitStarted(UpdateJournal journal,byte[] bytes) {
        var backup=BackupPath(journal.Root,journal.Backup);
        bool proved=false;
        try {
            var proof=ProtectedData.Protect(Encoding.UTF8.GetBytes("started-v1"),Digest(bytes),DataProtectionScope.CurrentUser);
            WriteRecord(Path.Combine(backup,"started.bin"),proof);
            proved=true;
        } catch(Exception ex) { Trace.TraceWarning(ex.Message); }
        try {
            File.Move(Pending(journal.Root),Path.Combine(backup,"committed.bin"));
        } catch(Exception ex) {
            if(!proved)throw;
            // Keep both copies until the next start can retire the journal under the package lock.
            Trace.TraceWarning(ex.Message);
            return;
        }
        DropCopy(journal.Root);
        MarkCompleted(backup);
    }

    static string BackupPath(string root,string name) {
        if(!Regex.IsMatch(name,@"\A[0-9]{14}-[0-9a-f]{32}\z"))throw new IOException("更新备份目录无效");
        return Path.Combine(root,".xingshu-updates",name);
    }

    // Idempotent across a second interruption. Validate every recovery source and destination first.
    static void Restore(UpdateJournal journal) {
        string root=journal.Root, backup=BackupPath(root,journal.Backup), hub=HubName(journal.Installed);
        var before=journal.Before; var after=journal.After;
        if(before.Count!=after.Count || !before.ContainsKey(hub) || before[hub]==null || after.Count>10000)
            throw new IOException("更新恢复记录不完整");
        var restore=new List<string>();
        foreach(var pair in after) {
            var name=pair.Key;
            if(!before.ContainsKey(name) || (journal.Installed ? name!=hub : !PortableFile(name)))
                throw new IOException("恢复记录包含不支持的文件");
            string rel=SafeRelative(name), target=Path.Combine(root,rel), saved=Path.Combine(backup,rel);
            NoLinks(target); NoLinks(saved);
            string actual=File.Exists(target)?Hash(target):null;
            if(actual==before[name])continue;
            if(actual!=null && actual!=pair.Value)throw new IOException("文件已被其他程序修改，停止还原："+name);
            if(before[name]!=null && Hash(saved)!=before[name])throw new IOException("备份校验失败："+name);
            restore.Add(name);
        }
        foreach(string name in restore.OrderBy(n => n==hub)) {
            string rel=SafeRelative(name), target=Path.Combine(root,rel), saved=Path.Combine(backup,rel);
            NoLinks(target); NoLinks(saved);
            string actual=File.Exists(target)?Hash(target):null;
            if(actual!=null && actual!=after[name])throw new IOException("还原期间文件已变化："+name);
            if(before[name]==null) { File.Delete(target); continue; }
            Directory.CreateDirectory(Path.GetDirectoryName(target));
            string temp=target+".rollback-"+Guid.NewGuid().ToString("N");
            try {
                CopyDurable(saved,temp,before[name]);
                ReplaceChecked(temp,target,actual);
                if(Hash(target)!=before[name])throw new IOException("还原校验失败："+name);
            } finally { if(File.Exists(temp))File.Delete(temp); }
        }
        File.Delete(Pending(root));
        DropCopy(root);
    }

    sealed class DamagedJournal : Exception {
        internal DamagedJournal(Exception inner):base("无法验证更新恢复记录和副本。",inner) {}
    }

    static UpdateJournal ReadJournal(string path,out byte[] bytes) {
        NoLinks(path);
        if(new FileInfo(path).Length>8*1024*1024)throw new InvalidDataException("恢复记录过大");
        bytes=File.ReadAllBytes(path);
        var plain=ProtectedData.Unprotect(bytes,null,DataProtectionScope.CurrentUser);
        var journal=Json.Deserialize<UpdateJournal>(Encoding.UTF8.GetString(plain));
        if(journal==null || journal.Before==null || journal.After==null || String.IsNullOrEmpty(journal.Backup))
            throw new InvalidDataException("恢复记录不完整");
        return journal;
    }

    static void VerifyCurrent(string root,Dictionary<string,string> expected,bool installed) {
        if(!expected.ContainsKey(HubName(installed)))throw new IOException("缺少启动器指纹");
        foreach(var file in expected) {
            if(installed ? file.Key!=HubName(true) : !PortableFile(file.Key))throw new IOException("核验文件范围无效");
            string target=Path.Combine(root,SafeRelative(file.Key));
            NoLinks(target);
            if(file.Value==null) {
                if(File.Exists(target))throw new IOException("旧文件重新出现，暂停更新确认："+file.Key);
            } else if(!File.Exists(target) || Hash(target)!=file.Value)
                throw new IOException("已安装文件与已验证版本不一致："+file.Key);
        }
    }

    internal static void Recover(string root,bool installed) {
        root=Path.GetFullPath(root);
        var path=Pending(root);
        NoLinks(path);
        if(!File.Exists(path))throw new IOException("没有待恢复的更新。");
        UpdateJournal journal;
        byte[] bytes;
        bool fromCopy=false;
        try { journal=ReadJournal(path,out bytes); }
        catch(Exception first) {
            Trace.TraceWarning(first.Message);
            try { journal=ReadJournal(PendingCopy(root),out bytes); fromCopy=true; }
            catch(Exception second) { throw new DamagedJournal(second); }
        }
        if(!String.Equals(journal.Root,root,StringComparison.OrdinalIgnoreCase) || journal.Installed!=installed)
            throw new IOException("恢复记录与当前安装位置不一致");
        sourceVersion=journal.PreviousVersion??sourceVersion;
        targetVersion=journal.TargetVersion;
        if(installed && !String.IsNullOrEmpty(journal.UninstallerHash)) {
            string uninstaller=Path.Combine(root,"uninstall.exe");
            NoLinks(uninstaller);
            string currentUninstaller=File.Exists(uninstaller)?Hash(uninstaller):null;
            if(currentUninstaller!=null && currentUninstaller!=journal.UninstallerHash) {
                // An external NSIS reinstall/repair replaced uninstall.exe and the executable.
                // Retire the stale journal instead of downgrading or blocking the fresh installation.
                ArchivePendingRecords(root);
                Record("repaired","检测到外部安装程序已覆盖安装，已清理旧更新记录");
                return;
            }
        }
        var backup=BackupPath(root,journal.Backup);
        var proof=Path.Combine(backup,"started.bin");
        NoLinks(proof);
        // File.Exists also returns false on access errors. Only a genuinely missing proof permits rollback.
        byte[] confirmation=null;
        try {
            if(new FileInfo(proof).Length>8192)throw new InvalidDataException("启动确认凭据过大");
            confirmation=File.ReadAllBytes(proof);
        } catch(FileNotFoundException) {}
        if(confirmation!=null) {
            var plain=ProtectedData.Unprotect(confirmation,Digest(bytes),DataProtectionScope.CurrentUser);
            if(Encoding.UTF8.GetString(plain)!="started-v1")throw new IOException("启动确认凭据无效");
            VerifyCurrent(root,journal.After,installed);
            File.Move(path,Path.Combine(backup,fromCopy?"damaged-primary.bin":"committed.bin"));
            DropCopy(root);
            MarkCompleted(backup);
            Record("confirmed",null);
            return;
        }
        if(fromCopy) {
            // Keep the damaged original for diagnosis before the verified restoration removes pending.bin.
            File.Copy(path,Path.Combine(backup,"damaged-"+Guid.NewGuid().ToString("N")+".bin"),false);
        }
        Restore(journal);
        Record("recovered",null);
    }

    // Only the most recent committed transaction for this exact portable
    // package can establish ownership. Never infer ownership from a folder name.
    static Dictionary<string,string> RetiredFiles(string root,IEnumerable<string> incoming) {
        var retired=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        try {
            var parent=Path.Combine(root,".xingshu-updates");
            if(!Directory.Exists(parent))return retired;
            NoLinks(Pending(root));
            var previous=Directory.GetDirectories(parent)
                .Where(dir => Regex.IsMatch(Path.GetFileName(dir),"^[0-9]{14}-[a-f0-9]{32}$")
                    && File.Exists(Path.Combine(dir,"completed.txt")))
                .OrderByDescending(dir => File.GetLastWriteTimeUtc(Path.Combine(dir,"completed.txt"))).FirstOrDefault();
            if(previous==null)return retired;
            byte[] ignored;
            var journal=ReadJournal(Path.Combine(previous,"committed.bin"),out ignored);
            if(journal.Installed || journal.Backup!=Path.GetFileName(previous)
                || !String.Equals(journal.Root,Path.GetFullPath(root),StringComparison.OrdinalIgnoreCase))return retired;
            foreach(string required in new[]{HubName(false),"release.json"}) {
                var current=Path.Combine(root,SafeRelative(required));
                NoLinks(current);
                if(!File.Exists(current) || Hash(current)!=journal.After[required])return retired;
            }
            var keep=new HashSet<string>(incoming,StringComparer.OrdinalIgnoreCase);
            foreach(var pair in journal.After) {
                if(pair.Value==null || keep.Contains(pair.Key) || !PortableFile(pair.Key)
                    || pair.Key==HubName(false) || pair.Key=="release.json")continue;
                string file=Path.Combine(root,SafeRelative(pair.Key));
                NoLinks(file);
                if(File.Exists(file) && Hash(file)==pair.Value)retired.Add(pair.Key,pair.Value);
            }
        } catch(Exception ex) {
            // Missing/old inventories and unreadable files cannot authorize deletion.
            Trace.TraceWarning(ex.Message);
            retired.Clear();
        }
        return retired;
    }

    static void Apply(string root,string stage,Dictionary<string,string> files,string backup,int failAt,Action confirm,bool installed) {
        root=Path.GetFullPath(root);
        var retired=installed?new Dictionary<string,string>():RetiredFiles(root,files.Keys);
        var after=new Dictionary<string,string>(files,StringComparer.OrdinalIgnoreCase);
        // A null after-hash records a removal. The same journal restores it on failure or power loss.
        foreach(var name in retired.Keys)after.Add(name,null);
        string uninstallerHash=null;
        if(installed) {
            string uninstaller=Path.Combine(root,"uninstall.exe");
            NoLinks(uninstaller);
            if(File.Exists(uninstaller))uninstallerHash=Hash(uninstaller);
        }
        var journal=new UpdateJournal { Root=root, Backup=Path.GetFileName(backup), Installed=installed,
            UninstallerHash=uninstallerHash, PreviousVersion=sourceVersion, TargetVersion=targetVersion,
            Before=new Dictionary<string,string>(), After=after };
        if(!String.Equals(BackupPath(root,journal.Backup),Path.GetFullPath(backup),StringComparison.OrdinalIgnoreCase))
            throw new IOException("更新备份位置无效");
        Directory.CreateDirectory(backup);
        foreach(var file in after) {
            string rel=SafeRelative(file.Key), target=Path.Combine(root,rel), source=Path.Combine(stage,rel);
            NoLinks(target); NoLinks(source);
            if(file.Value!=null && Hash(source)!=file.Value)throw new Exception("暂存更新文件已变化");
            var previous=File.Exists(target)?Hash(target):null;
            if(file.Value==null && previous!=retired[file.Key])throw new IOException("待清理的旧文件已变化，已取消更新");
            journal.Before[file.Key]=previous;
            if(previous!=null) {
                string saved=Path.Combine(backup,rel);
                NoLinks(saved);
                Directory.CreateDirectory(Path.GetDirectoryName(saved));
                CopyDurable(target,saved,previous);
            }
        }
        if(journal.Before[HubName(installed)]==null)throw new IOException("原启动器不存在");
        File.WriteAllText(Path.Combine(backup,"before.json"),Json.Serialize(journal.Before),new UTF8Encoding(false));
        var journalBytes=SaveJournal(journal);
        try {
            int written=0;
            // Keep the recovery-capable old executable in place until the rest of the package is complete.
            foreach(var file in after.OrderBy(f => f.Key==HubName(installed))) {
                string rel=SafeRelative(file.Key), target=Path.Combine(root,rel);
                NoLinks(target);
                string actual=File.Exists(target)?Hash(target):null;
                if(actual!=journal.Before[file.Key])throw new Exception("更新期间文件被其他程序修改，已停止");
                if(file.Value==null) {
                    if(!retired.ContainsKey(file.Key) || actual==null || actual!=retired[file.Key])
                        throw new IOException("旧文件已变化，停止清理");
                    File.Delete(target);
                    removedCount++;
                    if(++written==failAt)throw new IOException("Injected update failure");
                    continue;
                }
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                string temp=target+".update-"+Guid.NewGuid().ToString("N");
                try {
                    CopyDurable(Path.Combine(stage,rel),temp,file.Value);
                    ReplaceChecked(temp,target,actual);
                } finally { if(File.Exists(temp))File.Delete(temp); }
                if(Hash(target)!=file.Value)throw new Exception("写入后校验失败");
                if(++written==failAt)throw new IOException("Injected update failure");
            }
            if(confirm!=null)confirm();
        } catch(Exception failure) {
            try { Restore(journal); }
            catch(Exception e) { throw new Exception("更新中断，已保留恢复记录和备份："+backup+"\n"+e.Message); }
            Record("rolledBack",failure.Message);
            throw new RestoredUpdate("更新未完成，已恢复更新前文件："+failure.Message);
        }
        // A metadata error here must never enter the rollback handler for a live Hub.
        CommitStarted(journal,journalBytes);
    }

    sealed class RestoredUpdate : Exception {
        internal RestoredUpdate(string message):base(message) {}
    }
    sealed class StaleUpdate : Exception {
        internal StaleUpdate(string message):base(message) {}
    }
    internal static void ConfirmRelease(Dictionary<string,object> staged,Dictionary<string,object> latest,
                                        string channel,bool automatic,bool allowPreview) {
        if(latest["checkWarning"]!=null)throw new TransportException("暂时无法确认最新发布，请稍后重试",0,null);
        var current=latest["release"] as Dictionary<string,object>;
        string latestChannel=S(latest,"channel");
        bool channelMatch=latestChannel==channel || (!automatic && latestChannel=="unknown");
        if(!Convert.ToBoolean(latest["available"]) || current==null || N(current,"sequence")!=N(staged,"sequence")
            || S(current,"tag")!=S(staged,"tag") || !channelMatch
            || S((Dictionary<string,object>)current["desktop"],"sha256")!=S((Dictionary<string,object>)staged["desktop"],"sha256"))
            throw new StaleUpdate("此版本已撤回或已变化，请重新检查更新。");
        if(automatic && channel!="stable" && !(channel=="preview" && allowPreview))
            throw new StaleUpdate("当前发布类型未获自动安装授权，请重新检查。");
    }

    const long Reserve=32L*1024*1024;
    static void RequireSpace(string path,long bytes) {
        var drive=new DriveInfo(Path.GetPathRoot(Path.GetFullPath(path)));
        if(drive.AvailableFreeSpace<checked(bytes+Reserve))
            throw new InvalidOperationException(drive.Name+" 空间不足，至少需要 "+((bytes+Reserve+1048575)/1048576)+" MB 可用空间。");
    }
    internal static long InstallBytes(string root,string stage,IEnumerable<string> paths,bool installed) {
        long required=0,largestBackup=0;
        foreach(var name in paths) {
            if(installed && name!="Hub/xingshu-hub.exe")continue;
            string relative=SafeRelative(name);
            string target=Path.Combine(root,installed?"xingshu-hub.exe":relative);
            NoLinks(target);
            long previous=File.Exists(target)?new FileInfo(target).Length:0;
            largestBackup=Math.Max(largestBackup,previous);
            required=checked(required+previous+new FileInfo(Path.Combine(stage,relative)).Length);
        }
        if(!installed)foreach(var name in RetiredFiles(root,paths).Keys) {
            long length=new FileInfo(Path.Combine(root,SafeRelative(name))).Length;
            required=checked(required+length);
            largestBackup=Math.Max(largestBackup,length);
        }
        // Reserve room for a rollback copy even when the new executable is smaller.
        return checked(required+largestBackup);
    }
    static string CacheRoot() {
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"XingShu","Updates");
    }
    static string Cache() {
        string p=Path.Combine(CacheRoot(),Guid.NewGuid().ToString("N"));
        NoLinks(Path.Combine(p,"plan.json"));
        Directory.CreateDirectory(p);
        File.WriteAllText(Path.Combine(p,".hub-cache"),"1");
        return p;
    }
    static void DeleteTree(string path) {
        // Never follow a junction, including one substituted inside an old backup.
        NoLinks(Path.Combine(path,".check"));
        foreach(var entry in Directory.GetFileSystemEntries(path)) {
            var attr=File.GetAttributes(entry);
            if((attr&FileAttributes.ReparsePoint)!=0)throw new IOException("清理时跳过链接");
            if((attr&FileAttributes.Directory)!=0)DeleteTree(entry);
            else File.Delete(entry);
        }
        Directory.Delete(path,false);
    }
    static void Cleanup(string path) {
        try { if(Directory.Exists(path))DeleteTree(path); }
        catch(Exception ex) { Trace.TraceWarning(ex.Message); }
    }
    static bool OwnedCache(string path) {
        string name=Path.GetFileName(path);
        return Regex.IsMatch(name,"^[0-9a-f]{32}$")
            && String.Equals(Path.GetFullPath(path),Path.Combine(CacheRoot(),name),StringComparison.OrdinalIgnoreCase)
            && File.Exists(Path.Combine(path,".hub-cache"));
    }
    // A check only advertises a candidate. Preparation verifies the cached signed
    // envelope against the fresh release and rehashes the ZIP before any use.
    internal static bool MatchesCache(string dir,Dictionary<string,object> release,string channel,string scope,bool verify) {
        try {
            string planPath=Path.Combine(dir,"plan.json"), zip=Path.Combine(dir,"update.zip");
            NoLinks(planPath); NoLinks(zip);
            if(!File.Exists(planPath) || !File.Exists(zip) || new FileInfo(planPath).Length>1000000)return false;
            var plan=Object(File.ReadAllText(planPath));
            if(!plan.ContainsKey("installationId") || S(plan,"installationId")!=scope
                || S(plan,"channel")!=channel || S(plan,"tag")!=S(release,"tag"))return false;
            var asset=(Dictionary<string,object>)release["desktop"];
            if(new FileInfo(zip).Length!=N(asset,"size"))return false;
            var cached=Verify(S(plan,"envelope"),S(plan,"tag"));
            if(N(cached,"sequence")!=N(release,"sequence")
                || S((Dictionary<string,object>)cached["desktop"],"sha256")!=S(asset,"sha256"))return false;
            return !verify || Hash(zip)==S(asset,"sha256");
        } catch(Exception ex) { Trace.TraceWarning(ex.Message); return false; }
    }

    static string FindCache(Dictionary<string,object> release,string channel,bool verify) {
        if(installScope==null)return null;
        try {
            foreach(var dir in Directory.GetDirectories(CacheRoot()).Where(OwnedCache)
                    .OrderByDescending(Directory.GetLastWriteTimeUtc)) {
                if(MatchesCache(dir,release,channel,installScope,verify))return dir;
            }
        } catch(Exception ex) { Trace.TraceWarning(ex.Message); }
        return null;
    }

    static void PruneCache() {
        try {
            foreach(var dir in Directory.GetDirectories(CacheRoot())) {
                var modified=Directory.GetLastWriteTimeUtc(dir);
                if(OwnedCache(dir) && modified<DateTime.UtcNow.AddDays(-7))Cleanup(dir);
                if(Regex.IsMatch(Path.GetFileName(dir),"^worker-[A-Za-z0-9]{16}$")
                    && modified<DateTime.UtcNow.AddHours(-1) && File.Exists(Path.Combine(dir,".hub-worker"))) {
                    // Delete only the two known helper files. An active Windows executable stays locked.
                    try {
                        var helper=Path.Combine(dir,"XingShuUpdate.exe");
                        NoLinks(helper);
                        File.Delete(helper);
                        File.Delete(Path.Combine(dir,".hub-worker"));
                        Directory.Delete(dir,false);
                    } catch(Exception ex) { Trace.TraceWarning(ex.Message); }
                }
            }
        } catch(Exception ex) { Trace.TraceWarning(ex.Message); }
    }
    internal static void PruneBackups(string parent) {
        try {
            var completed=Directory.GetDirectories(parent)
                .Where(d => Regex.IsMatch(Path.GetFileName(d),"^[0-9]{14}-[0-9a-f]{32}$")
                    && File.Exists(Path.Combine(d,"before.json")) && File.Exists(Path.Combine(d,"completed.txt")))
                .OrderByDescending(d => File.GetLastWriteTimeUtc(Path.Combine(d,"completed.txt"))).ToArray();
            foreach(var old in completed.Skip(2))Cleanup(old);
        } catch(Exception ex) { Trace.TraceWarning(ex.Message); }
    }
    static void ConfirmLegacyWindow(Process child) {
        // Older Hubs cannot write a receipt. A splash or a process handle alone is not enough.
        var timer=Stopwatch.StartNew();
        var visible=Stopwatch.StartNew();
        IntPtr previous=IntPtr.Zero;
        bool warned=false;
        while(!child.WaitForExit(250)) {
            child.Refresh();
            IntPtr window=child.MainWindowHandle;
            if(window==IntPtr.Zero || window!=previous || !child.Responding)visible.Restart();
            else if(visible.Elapsed.TotalSeconds>=10)return;
            previous=window;
            if(!warned && timer.Elapsed.TotalSeconds>=90) {
                warned=true;
                Task.Run(() => MessageBox.Show("启动窗口还未就绪。若星枢无响应，请关闭窗口以恢复旧版。","星枢正在等待启动"));
            }
        }
        // A user may deliberately close a working legacy Hub before the observation period ends.
        if(child.ExitCode==0 && previous!=IntPtr.Zero && visible.Elapsed.TotalSeconds>=2)return;
        throw new IOException("新版星枢未能正常显示启动窗口");
    }

    internal static bool ClosedNormally(bool hiddenProbe,bool warned,int exitCode,string signal,int pid) {
        return !hiddenProbe && !warned && exitCode==0 && signal==pid.ToString();
    }

    static void DeleteQuietly(string path) {
        for(int i=0;i<5;i++) {
            try { if(File.Exists(path))File.Delete(path); return; }
            catch(IOException) { if(i==4)break; Thread.Sleep(50); }
            catch(Exception ex) { Trace.TraceWarning(ex.Message); return; }
        }
    }

    static string TryReadSignal(string path,bool retry) {
        int attempts=retry?10:1;
        for(int i=0;i<attempts;i++) {
            try { if(File.Exists(path))return File.ReadAllText(path); return null; }
            catch(IOException) { if(i+1==attempts)return null; Thread.Sleep(100); }
        }
        return null;
    }

    static void WaitProbeExit(Process child) {
        if(!child.WaitForExit(15000)) {
            try { child.Kill(); child.WaitForExit(5000); } catch {}
        }
    }

    static void StartAndConfirm(string executable,long sequence,bool onExit,bool usesReceipt) {
        string token=Guid.NewGuid().ToString("N");
        string dir=Path.GetDirectoryName(executable);
        string receipt=Path.Combine(dir,".xingshu-ready-"+token);
        string closed=Path.Combine(dir,".xingshu-closed-"+token);
        string permit=Path.Combine(dir,".xingshu-launch-"+token);
        var info=new ProcessStartInfo(executable) { WorkingDirectory=dir,UseShellExecute=false };
        info.EnvironmentVariables["XINGSHU_UPDATE_TOKEN"]=token;
        info.EnvironmentVariables["XINGSHU_UPDATE_SEQUENCE"]=sequence.ToString();
        info.EnvironmentVariables["XINGSHU_UPDATE_CLOSE"]=onExit?"1":"0";
        using(File.Create(permit)) {}
        try {
            using(var child=Process.Start(info)) {
                if(child==null)throw new IOException("新版星枢未能启动");
                if(!usesReceipt) { ConfirmLegacyWindow(child); return; }
                var timer=Stopwatch.StartNew();
                bool warned=false;
                while(true) {
                    bool exited=child.WaitForExit(250);
                    if(TryReadSignal(receipt,exited)==child.Id.ToString()) {
                        if(onExit)WaitProbeExit(child);
                        return;
                    }
                    if(exited) {
                        var signal=TryReadSignal(closed,true);
                        if(ClosedNormally(onExit,warned,child.ExitCode,signal,child.Id))return;
                        throw new IOException("新版星枢在就绪前退出");
                    }
                    if(timer.Elapsed.TotalSeconds>=90) {
                        if(onExit) {
                            try { child.Kill(); child.WaitForExit(5000); } catch {}
                            throw new IOException("新版星枢后台验证超时，已自动恢复旧版");
                        }
                        if(!warned) {
                            warned=true;
                            Task.Run(() => MessageBox.Show("新版本尚未确认启动。若窗口无响应，请关闭新版星枢，关闭后将自动恢复旧版。",
                                "星枢正在等待启动确认",MessageBoxButtons.OK,MessageBoxIcon.Warning));
                        }
                    }
                }
            }
        } finally {
            DeleteQuietly(receipt);
            DeleteQuietly(closed);
            DeleteQuietly(permit);
        }
    }
    static FileStream LockPackage(string root) {
        string path=Path.Combine(root,".xingshu-update.lock");
        NoLinks(path);
        return new FileStream(path,FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
    }

    static void WaitForPackageExit(string root) {
        // A second click can briefly map the EXE while the startup guard is exiting.
        for(int i=0;;i++) {
            try { CheckPackageProcesses(root,0); return; }
            catch(IOException) { if(i>=8)throw; Thread.Sleep(200); }
        }
    }

    static void ArchivePendingRecords(string root) {
        string primary=Pending(root), copy=PendingCopy(root);
        NoLinks(primary); NoLinks(copy);
        var archive=Path.Combine(root,".xingshu-updates","damaged-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(archive);
        if(File.Exists(copy))File.Move(copy,Path.Combine(archive,"pending-copy.bin"));
        if(File.Exists(primary))File.Move(primary,Path.Combine(archive,"pending.bin"));
    }

    // Never use paths or hashes from a damaged journal. An independent signed
    // package can prove a complete installation without overwriting user files.
    internal static void RetireDamagedRecords(string root,bool installed,Dictionary<string,string> files) {
        if(installed)files=new Dictionary<string,string> { {HubName(true),files[HubName(false)]} };
        VerifyCurrent(root,files,installed);
        ArchivePendingRecords(root);
    }

    static bool OfferRepair(string root,bool installed,Exception failure) {
        string folder=Path.Combine(root,".xingshu-updates");
        var choice=MessageBox.Show("自动恢复未完成，已保留备份。\n"+failure.Message+"\n\n"
            +"是：下载官方最新正式版以核验本地文件。全部匹配时隔离损坏记录并启动，不会覆盖本地文件。\n"
            +"否：打开本地备份目录。\n取消：退出并保留现场。",
            "星枢更新修复",MessageBoxButtons.YesNoCancel,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button3);
        if(choice==DialogResult.No) {
            NoLinks(Pending(root));
            Process.Start(new ProcessStartInfo(folder) { UseShellExecute=true });
        }
        if(choice!=DialogResult.Yes)return false;
        string cache=null;
        try {
            long assetId; bool domestic;
            var latest=CheckInternal(0,false,out assetId,out domestic);
            if(!Convert.ToBoolean(latest["available"]) || latest["checkWarning"]!=null || S(latest,"channel")!="stable")
                throw new IOException("暂时无法确认官方正式版，请稍后重试。");
            var manifest=(Dictionary<string,object>)latest["release"];
            var asset=(Dictionary<string,object>)manifest["desktop"];
            cache=Cache();
            RequireSpace(cache,N(asset,"size"));
            var zip=Path.Combine(cache,"update.zip");
            DownloadWithFallback(CandidateUrls(AssetUrl(manifest,"desktop"),assetId,true),zip,N(asset,"size"),S(asset,"sha256"));
            var stage=Path.Combine(cache,"verify");
            Directory.CreateDirectory(stage);
            var expected=Extract(zip,stage,manifest);
            WaitForPackageExit(root);
            RetireDamagedRecords(root,installed,expected);
            targetVersion=S(manifest,"version");
            Record("repaired",null);
            return true;
        } catch(Exception ex) {
            if(MessageBox.Show("无法确认当前文件完整，已保留恢复记录。\n"+ex.Message
                +"\n\n是否打开官方发布页？可重新安装正式版或把完整 ZIP 解压到新目录。",
                "星枢更新修复",MessageBoxButtons.YesNo,MessageBoxIcon.Warning)==DialogResult.Yes)
                Process.Start(new ProcessStartInfo(Releases) { UseShellExecute=true });
            return false;
        } finally { if(cache!=null)Cleanup(cache); }
    }

    static int RecoverAtStartup(Dictionary<string,object> request,ref bool sentReady) {
        string root=Path.GetFullPath(S(request,"root"));
        bool installed=Convert.ToBoolean(request["installed"]);
        string exe=Path.Combine(root,SafeRelative(HubName(installed)));
        NoLinks(exe);
        using(var parent=Process.GetProcessById(Convert.ToInt32(request["pid"])))
        using(var gate=LockPackage(root)) {
            if(!String.Equals(parent.MainModule.FileName,exe,StringComparison.OrdinalIgnoreCase))
                throw new IOException("启动器路径和恢复位置不一致");
            if(!File.Exists(Pending(root)))throw new IOException("更新恢复已结束，请重新启动。");
            Print(new { ready=true });
            sentReady=true;
            // The bootstrap process is holding the EXE. Recover only after it has left.
            if(!parent.WaitForExit(45000))throw new IOException("启动器未退出，无法恢复");
            WaitForPackageExit(root);
            try { Recover(root,installed); }
            catch(Exception failure) {
                // Invalid proof, broken metadata and missing backups must all lead
                // to the same verified repair path, never a repeated blind retry.
                Record("recoveryFailed",failure.Message);
                if(!OfferRepair(root,installed,failure))return 1;
            }
        }
        Process.Start(new ProcessStartInfo(exe) { WorkingDirectory=Path.GetDirectoryName(exe),UseShellExecute=false });
        return 0;
    }
    static void CheckPackageProcesses(string root, int parentPid) {
        string prefix=Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar)+Path.DirectorySeparatorChar;
        int selfPid=Process.GetCurrentProcess().Id;
        foreach(var p in Process.GetProcesses()) {
            using(p) {
                try {
                    if(p.Id!=selfPid && p.Id!=parentPid &&
                        p.MainModule.FileName.StartsWith(prefix,StringComparison.OrdinalIgnoreCase))
                        throw new IOException("本包内程序仍在运行："+p.ProcessName+"（PID "+p.Id+"）。请等待安装任务完成并关闭配套程序，再重试更新。");
                } catch(System.ComponentModel.Win32Exception) {} catch(InvalidOperationException) {}
            }
        }
    }
    static string installScope,sourceVersion,targetVersion;
    static int removedCount;
    internal static void AppendHistory(string path,string status,string from,string to,string detail,int removed) {
        NoLinks(path);
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        var previousHash=File.Exists(path)?Hash(path):null;
        List<object> entries=null;
        if(previousHash!=null && new FileInfo(path).Length<1048576) {
            try { entries=Json.Deserialize<List<object>>(File.ReadAllText(path)); }
            catch(Exception ex) { Trace.TraceWarning(ex.Message); }
        }
        if(entries==null)entries=new List<object>();
        if(detail!=null && detail.Length>400)detail=detail.Substring(0,400);
        entries.Add(new { at=DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffZ"),status=status,
            previous=from,version=to,detail=detail,removed=removed });
        if(entries.Count>100)entries.RemoveRange(0,entries.Count-100);
        string temp=path+"."+Guid.NewGuid().ToString("N");
        try {
            File.WriteAllText(temp,Json.Serialize(entries),new UTF8Encoding(false));
            ReplaceChecked(temp,path,previousHash);
        } finally { if(File.Exists(temp))File.Delete(temp); }
    }

    static void Record(string status,string detail) {
        // Diagnostic logging must not affect installation or rollback.
        if(installScope==null)return;
        try {
            AppendHistory(Path.Combine(CacheRoot(),"history-"+installScope+".json"),status,sourceVersion,
                targetVersion,detail,status=="installed"?removedCount:0);
        } catch(Exception ex) { Trace.TraceWarning(ex.Message); }
    }

    static void Print(object value) { Console.WriteLine(Json.Serialize(value)); Console.Out.Flush(); }
    [STAThread] static int Main(string[] args) {
        // A GUI parent has no console code page. Always use the same UTF-8 IPC as Rust.
        Console.InputEncoding=new UTF8Encoding(false);
        Console.OutputEncoding=new UTF8Encoding(false);
        bool applying=args.Length>0&&args[0]=="--apply", sentReady=false, parentExited=false; string original=null, targetRoot=null, cachePath=null, stage=null, downloading=null;
        bool onExit=false, recovering=args.Length>0&&args[0]=="--recover";
        string originalHash=null;
        try {
            ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
            var request=Object(Console.In.ReadLine());
            if(request.ContainsKey("installationId") && Regex.IsMatch(S(request,"installationId"),"^[a-f0-9]{64}$"))
                installScope=S(request,"installationId");
            if(request.ContainsKey("currentVersion"))sourceVersion=S(request,"currentVersion");
            if(recovering)return RecoverAtStartup(request,ref sentReady);
            if(applying) {
                string cache=S(request,"cache"), root=S(request,"root"); cachePath=cache; targetRoot=root;
                Dictionary<string,object> plan,m;
                try {
                    plan=Object(File.ReadAllText(Path.Combine(cache,"plan.json")));
                    m=Verify(S(plan,"envelope"),S(plan,"tag"));
                } catch(Exception ex) { throw new StaleUpdate("暂存清单不可用，请重新下载。"+ex.Message); }
                if(N(m,"sequence")!=N(request,"sequence"))throw new StaleUpdate("暂存的更新版本已变化");
                targetVersion=S(m,"version");
                bool installed=Convert.ToBoolean(request["installed"]);
                onExit=Convert.ToBoolean(request["onExit"]);
                if(!OwnedCache(cache) || installScope==null || !plan.ContainsKey("installationId")
                    || S(plan,"installationId")!=installScope)throw new StaleUpdate("请重新下载更新包。");
                if(installed) {
                    using(var key=Microsoft.Win32.Registry.CurrentUser.OpenSubKey(UninstallKey)) {
                        if(!IsInstalledHere(key,root))throw new Exception("星枢安装位置与登记信息不一致");
                    }
                }
                if(N(m,"sequence")<=N(request,"current"))throw new Exception("拒绝安装旧版本");
                NoLinks(Path.Combine(cache,"update.zip"));
                stage=Path.Combine(cache,"apply-"+Guid.NewGuid().ToString("N")); Directory.CreateDirectory(stage);
                Dictionary<string,string> files;
                try { files=Extract(Path.Combine(cache,"update.zip"),stage,m); }
                catch(InvalidOperationException) { throw; }
                catch(IOException) { throw; }
                catch(Exception ex) { throw new StaleUpdate("更新包失效，请重新下载。"+ex.Message); }
                bool usesReceipt=UsesReceipt(stage);
                if(onExit && !usesReceipt)throw new InvalidOperationException("此版本需在前台重启验证，不支持退出时安装。");
                bool automatic=Convert.ToBoolean(request["automatic"]);
                bool allowPreview=Convert.ToBoolean(request["allowPreview"]);
                if(automatic) {
                    // One fresh lookup per unattended auto-install, never on each idle poll.
                    var latest=Check(N(request,"current"),Convert.ToBoolean(request["preview"]));
                    ConfirmRelease(m,latest,S(plan,"channel"),true,allowPreview);
                } else if(!onExit) {
                    // Explicit manual install: verify against latest when online, but do not block
                    // an already RSA-signed + SHA-256-verified cached package when offline.
                    try {
                        var latest=Check(N(request,"current"),Convert.ToBoolean(request["preview"]));
                        if(latest["checkWarning"]==null)
                            ConfirmRelease(m,latest,S(plan,"channel"),false,allowPreview);
                    } catch(TransportException ex) { Trace.TraceWarning(ex.Message); }
                }
                RequireSpace(root,InstallBytes(root,stage,files.Keys,installed));
                original=Path.Combine(installed?Path.GetFullPath(root):Path.Combine(Path.GetFullPath(root),"Hub"),"xingshu-hub.exe"); NoLinks(original);
                originalHash=Hash(original);
                int pid=Convert.ToInt32(request["pid"]);
                using(var parent=Process.GetProcessById(pid)) {
                    if(!String.Equals(Path.GetFullPath(parent.MainModule.FileName),original,StringComparison.OrdinalIgnoreCase))throw new Exception("更新目标与当前 Hub 不一致");
                    // A process-held lock prevents two workers writing the same package.
                    using(var gate=LockPackage(root)) {
                        if(File.Exists(Pending(root)))throw new InvalidOperationException("上次更新未完成，请先重启星枢恢复。");
                        // Reject occupied files while the original Hub is still open.
                        CheckPackageProcesses(root,pid);
                        Print(new { ready=true });
                        sentReady=true;
                        // If the caller timed out, lost focus or found a new game, EOF cancels handoff.
                        if(Console.In.ReadLine()!="commit")return 1;
                        if(!parent.WaitForExit(45000))throw new Exception("Hub 未退出，取消本次更新");
                        parentExited=true;
                        // Do not overwrite another running Hub or maintenance worker from this package.
                        WaitForPackageExit(root);
                        string backups=Path.Combine(root,".xingshu-updates");
                        string backup=Path.Combine(backups,DateTime.UtcNow.ToString("yyyyMMddHHmmss")+"-"+Guid.NewGuid().ToString("N"));
                        ApplyDesktop(root,stage,files,backup,installed,0,() => StartAndConfirm(original,N(m,"sequence"),onExit,usesReceipt));
                        Record("installed",null);
                        if(installed)UpdateDisplayVersion(root,S(m,"version"));
                        if(!File.Exists(Pending(root)))PruneBackups(backups);
                    }
                }
                Cleanup(cache);
                return 0;
            }
            PruneCache();
            long current=N(request,"current"); bool preview=Convert.ToBoolean(request["preview"]);
            long desktopAssetId=0; bool usedDomesticMirror=false;
            var result=CheckInternal(current,preview,out desktopAssetId,out usedDomesticMirror);
            bool preparing=args.Length>0&&args[0]=="--download";
            if(!preparing && Convert.ToBoolean(result["available"]) && result["checkWarning"]==null)
                result["cached"]=FindCache((Dictionary<string,object>)result["release"],S(result,"channel"),false)!=null;
            if(preparing) {
                if(result["checkWarning"]!=null)throw new Exception("更新检查尚未完成，请重新检查后下载");
                if(!Convert.ToBoolean(result["available"]))throw new Exception("未发现可用更新，请重新检查");
                var m=(Dictionary<string,object>)result["release"];
                targetVersion=S(m,"version");
                if(N(m,"sequence")!=N(request,"sequence"))throw new Exception("发布版本已变化，请重新检查后下载");
                var asset=(Dictionary<string,object>)m["desktop"];
                long size=N(asset,"size");
                string cache=FindCache(m,S(result,"channel"),true);
                bool reused=cache!=null;
                result["reusedCache"]=reused;
                if(reused || !request.ContainsKey("cachedOnly") || !Convert.ToBoolean(request["cachedOnly"])) {
                    reportTransfer=true;
                    if(!reused) {
                        cache=Cache();
                        downloading=cache;
                        RequireSpace(cache,size);
                        string host=DownloadWithFallback(CandidateUrls(AssetUrl(m,"desktop"),desktopAssetId,true),
                            Path.Combine(cache,"update.zip"),size,S(asset,"sha256"));
                        result["downloadSource"]=FormatSourceLabel(host,false);
                    }
                    Transfer(size,size,true,true);
                    stage=Path.Combine(cache,"checked-"+Guid.NewGuid().ToString("N"));
                    Directory.CreateDirectory(stage);
                    Extract(Path.Combine(cache,"update.zip"),stage,m);
                    result["legacyStartup"]=!UsesReceipt(stage);
                    if(!reused) {
                        var plan=new { tag=S(m,"tag"),envelope=S(result,"envelope"),channel=S(result,"channel"),installationId=installScope };
                        WriteRecord(Path.Combine(cache,"plan.json"),Encoding.UTF8.GetBytes(Json.Serialize(plan)));
                    }
                    result["cache"]=cache;
                    downloading=null;
                    Record(reused?"reused":"downloaded",null);
                }
            }
            result.Remove("envelope"); Print(result); return 0;
        } catch(Exception e) {
            if(recovering) {
                if(!sentReady) {
                    int code=e.HResult&65535;
                    try { Print(new { ready=false, error=e.Message }); Console.Out.Close(); } catch {}
                    // Another update or recovery worker already holds .xingshu-update.lock (double-click race).
                    if(e is IOException && (code==32 || code==33))return 0;
                }
                Record("recoveryFailed",e.Message);
                MessageBox.Show("自动恢复未完成，已保留备份。请关闭星枢相关程序后重试。守护程序报告："+e.Message,
                    "星枢更新恢复",MessageBoxButtons.OK,MessageBoxIcon.Warning);
                return 1;
            }
            if(applying && sentReady && !(e is RestoredUpdate))Record("failed",e.Message);
            else if(args.Length>0 && args[0]=="--download")Record("downloadFailed",e.Message);
            if(!sentReady) {
                string code=e is StaleUpdate || e is FileNotFoundException || e is DirectoryNotFoundException
                    ?"UPDATE_STALE":e is IOException || e is TransportException?"UPDATE_BUSY":"APP_UPDATE";
                try { Print(new { error=e.Message,code=code }); } catch {}
            }
            if(applying&&sentReady) { if(cachePath!=null)try { File.WriteAllText(Path.Combine(cachePath,"update-error.txt"),e.ToString()); } catch {}
                if(parentExited && !onExit && original!=null && (targetRoot==null || !File.Exists(Pending(targetRoot))) && File.Exists(original))try {
                    if(Hash(original)==originalHash)Process.Start(new ProcessStartInfo(original){WorkingDirectory=Path.GetDirectoryName(original),UseShellExecute=false});
                } catch {}
                MessageBox.Show(e.Message+"\n更新不会改动游戏目录。", "星枢更新未完成",MessageBoxButtons.OK,MessageBoxIcon.Warning);
            }
            return 1;
        } finally {
            if(stage!=null)Cleanup(stage);
            if(downloading!=null)Cleanup(downloading);
        }
    }
}
