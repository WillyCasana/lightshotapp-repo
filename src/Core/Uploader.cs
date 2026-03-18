using System.Net.Http;
using System.Net.Http.Headers;
using System.IO;
using System.Text.Json;
using System.Windows.Media.Imaging;

namespace LigthShotApp.src.Core;

public sealed class Uploader
{
    private readonly HttpClient _httpClient = new();

    public async Task<string> UploadToImgurAsync(BitmapSource image, string? clientId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(clientId))
        {
            return "Set Imgur Client ID in settings to enable upload.";
        }

        var pngBytes = ToPngBytes(image);
        using var content = new MultipartFormDataContent
        {
            { new ByteArrayContent(pngBytes), "image", "capture.png" }
        };
        _httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Client-ID", clientId);

        using var response = await _httpClient.PostAsync("https://api.imgur.com/3/image", content, cancellationToken);
        response.EnsureSuccessStatusCode();

        var json = await response.Content.ReadAsStringAsync(cancellationToken);
        using var doc = JsonDocument.Parse(json);
        return doc.RootElement.GetProperty("data").GetProperty("link").GetString() ?? "Upload succeeded without link.";
    }

    private static byte[] ToPngBytes(BitmapSource source)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(source));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }
}
