using System.Net;
using System.Net.Http.Headers;

namespace Mira.Infrastructure.Storage;

public sealed class SupabasePrivateFileStorage(
    HttpClient client,
    string bucket,
    LocalPrivateFileStorage staging) : IPrivateFileStorage
{
    public async Task<StoredFile> SaveAsync(
        Stream source, string extension, long maxBytes, CancellationToken cancellationToken = default)
    {
        var file = await staging.SaveAsync(source, extension, maxBytes, cancellationToken);

        try
        {
            await using var stream = await staging.OpenReadAsync(file.StorageKey, cancellationToken)
                ?? throw new IOException("The staged upload could not be opened.");
            using var content = new StreamContent(stream);
            content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");

            using var response = await client.PostAsync(ObjectPath(file.StorageKey), content, cancellationToken);
            EnsureSuccess(response);
            return file;
        }
        finally
        {
            await staging.DeleteAsync(file.StorageKey, CancellationToken.None);
        }
    }

    public async Task<Stream?> OpenReadAsync(string storageKey, CancellationToken cancellationToken = default)
    {
        using var response = await client.GetAsync(
            ObjectPath(storageKey, authenticated: true), HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        EnsureSuccess(response);
        var temporary = new FileStream(
            Path.Combine(Path.GetTempPath(), $"mira-download-{Guid.NewGuid():N}"),
            FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 64 * 1024,
            FileOptions.Asynchronous | FileOptions.DeleteOnClose);
        try
        {
            await response.Content.CopyToAsync(temporary, cancellationToken);
            temporary.Position = 0;
            return temporary;
        }
        catch
        {
            await temporary.DisposeAsync();
            throw;
        }
    }

    public async Task<bool> DeleteAsync(string storageKey, CancellationToken cancellationToken = default)
    {
        using var response = await client.DeleteAsync(ObjectPath(storageKey), cancellationToken);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return false;
        }

        EnsureSuccess(response);
        return true;
    }

    private string ObjectPath(string storageKey, bool authenticated = false)
    {
        var segments = storageKey.Split('/');
        if (segments.Any(segment => segment is "" or "." or ".." || segment.Contains('\\')))
        {
            throw new ArgumentException("Invalid document storage key.", nameof(storageKey));
        }

        var key = string.Join('/', segments.Select(Uri.EscapeDataString));
        var prefix = authenticated ? "object/authenticated" : "object";
        return $"{prefix}/{Uri.EscapeDataString(bucket)}/{key}";
    }

    private static void EnsureSuccess(HttpResponseMessage response)
    {
        if (!response.IsSuccessStatusCode)
        {
            throw new IOException($"Private storage returned HTTP {(int)response.StatusCode}.");
        }
    }
}
