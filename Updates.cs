using System.Net.Http;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text.RegularExpressions;

namespace TideBar;

// No periodic checks. The network client is only created for a manual request.
internal static class Updates
{
    internal const string Page = "https://github.com/langji3/TideBar/releases";
    const string Latest = "https://api.github.com/repos/langji3/TideBar/releases/latest";
    const int MaxExecutable = 16 * 1024 * 1024;

    [DataContract]
    sealed class Release
    {
        [DataMember(IsRequired = true)] public string tag_name = "";
        [DataMember(IsRequired = true)] public bool draft = false;
        [DataMember(IsRequired = true)] public bool prerelease = false;
        [DataMember] public Asset[] assets = [];
    }
    [DataContract]
    sealed class Asset
    {
        [DataMember] public string name = "";
        [DataMember] public string state = "";
        [DataMember] public string browser_download_url = "";
        [DataMember] public string digest = "";
        [DataMember] public int size = 0;
    }
    internal sealed record Offer(Version Version, string Hash, int Size)
    {
        public string Address => Page + "/download/v" + Version.ToString(3) + "/TideBar.exe";
    }

    internal static Offer? Parse(byte[] bytes, Version current)
    {
        using var data = new MemoryStream(bytes);
        if (new DataContractJsonSerializer(typeof(Release)).ReadObject(data) is not Release release ||
            release.draft || release.prerelease || string.IsNullOrEmpty(release.tag_name) ||
            !Regex.IsMatch(release.tag_name, @"\Av[0-9]{1,5}\.[0-9]{1,5}\.[0-9]{1,5}\z") ||
            !Version.TryParse(release.tag_name.Substring(1) + ".0", out var version))
            throw new InvalidDataException("无法识别正式版版本号");
        if (version <= current) return null;
        var assets = release.assets?.Where(x => x?.name == "TideBar.exe").ToArray();
        if (assets == null || assets.Length != 1 || assets[0].state != "uploaded")
            throw new InvalidDataException("发布文件还未就绪");
        var file = assets[0];
        if (file.size < 1 || file.size > MaxExecutable || string.IsNullOrEmpty(file.digest) ||
            !Regex.IsMatch(file.digest, @"\Asha256:[0-9a-fA-F]{64}\z"))
            throw new InvalidDataException("缺少有效的文件校验信息");
        var offer = new Offer(version, file.digest.Substring(7).ToLowerInvariant(), file.size);
        if (file.browser_download_url != offer.Address) throw new InvalidDataException("下载地址不匹配");
        return offer;
    }

    static bool Trusted(Uri address)
    {
        if (!address.IsAbsoluteUri || address.Scheme != Uri.UriSchemeHttps || !address.IsDefaultPort ||
            address.UserInfo.Length != 0) return false;
        return address.IdnHost is "api.github.com" or "github.com" or
            "release-assets.githubusercontent.com" or "objects.githubusercontent.com";
    }

    static async Task<byte[]> Fetch(string address, int limit, CancellationToken cancel)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        timeout.CancelAfter(TimeSpan.FromSeconds(35));
        using var handler = new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false };
#if NETFRAMEWORK
        // The single-file build has no app.config. Avoid legacy TLS defaults.
        handler.SslProtocols = System.Security.Authentication.SslProtocols.Tls12;
#endif
        using var client = new HttpClient(handler);
        client.DefaultRequestHeaders.UserAgent.ParseAdd("TideBar/" + Installation.DisplayVersion);
        client.DefaultRequestHeaders.CacheControl = new() { NoCache = true };
        for (int attempt = 0; ; attempt++)
        {
            timeout.Token.ThrowIfCancellationRequested();
            try
            {
                Uri url = new(address);
                for (int hop = 0; hop < 5; hop++)
                {
                    if (!Trusted(url)) throw new InvalidDataException("拒绝未知的下载地址");
                    using var response = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
                    if ((int)response.StatusCode is 301 or 302 or 303 or 307 or 308)
                    {
                        if (response.Headers.Location == null) throw new InvalidDataException("下载链接无效");
                        url = new Uri(url, response.Headers.Location);
                        continue;
                    }
                    if ((int)response.StatusCode is 403 or 429) throw new InvalidDataException("GitHub 暂时限制了请求，请稍后再试");
                    response.EnsureSuccessStatusCode();
                    if (response.Content.Headers.ContentLength > limit) throw new InvalidDataException("文件超出大小限制");
                    using var input = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
                    using var close = timeout.Token.Register(input.Dispose);
                    using var buffer = new MemoryStream();
                    var block = new byte[32768];
                    int read;
                    while ((read = await input.ReadAsync(block, 0, block.Length, timeout.Token).ConfigureAwait(false)) > 0)
                    {
                        if (buffer.Length + read > limit) throw new InvalidDataException("文件超出大小限制");
                        buffer.Write(block, 0, read);
                    }
                    return buffer.ToArray();
                }
                throw new InvalidDataException("下载重定向次数过多");
            }
            catch (Exception e) when (attempt < 3 && (e is HttpRequestException || e is IOException && e is not InvalidDataException))
            {
                await Task.Delay(350 * (attempt + 1), timeout.Token).ConfigureAwait(false);
            }
        }
    }

    internal static async Task<Offer?> Check(Version current, CancellationToken cancel)
    {
        var bytes = await Fetch(Latest, 1024 * 1024, cancel).ConfigureAwait(false);
        return Parse(bytes, current);
    }

    internal static void Verify(string file, Offer offer)
    {
        if (new FileInfo(file).Length != offer.Size || Installation.Hash(file) != offer.Hash ||
            Installation.Inspect(file) != offer.Version)
            throw new InvalidDataException("下载文件校验失败，已保留原版本");
    }

    internal static async Task<Guid> Download(Installation install, Offer offer, CancellationToken cancel)
    {
        var bytes = await Fetch(offer.Address, offer.Size, cancel).ConfigureAwait(false);
        cancel.ThrowIfCancellationRequested();
        install.EnsureFolder();
        Guid id = Guid.NewGuid();
        string path = install.Stage(id);
        try
        {
            using (var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                file.Write(bytes, 0, bytes.Length);
            Verify(path, offer);
            cancel.ThrowIfCancellationRequested();
            return id;
        }
        catch { Installation.TryDelete(path); throw; }
    }
}
