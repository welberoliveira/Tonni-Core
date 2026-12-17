using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;

namespace Tonni.Infrastructure;

public interface IObjectStore
{
    Task PutAsync(string key, byte[] content, string mediaType, CancellationToken ct);
    Task<byte[]?> GetAsync(string key, CancellationToken ct);
    Task DeleteAsync(string key, CancellationToken ct);
}

public sealed class S3ObjectStore(string endpoint, string bucket, string accessKey, string secretKey) : IObjectStore, IDisposable
{
    private readonly AmazonS3Client client = new(new BasicAWSCredentials(accessKey, secretKey), new AmazonS3Config
    {
        ServiceURL = endpoint, ForcePathStyle = true, AuthenticationRegion = "us-east-1",
        RequestChecksumCalculation = RequestChecksumCalculation.WHEN_REQUIRED,
        ResponseChecksumValidation = ResponseChecksumValidation.WHEN_REQUIRED
    });

    public async Task EnsureBucketAsync(CancellationToken ct)
    {
        try { await client.PutBucketAsync(new PutBucketRequest { BucketName = bucket }, ct); }
        catch (AmazonS3Exception ex) when (ex.ErrorCode is "BucketAlreadyOwnedByYou" or "BucketAlreadyExists")
        {
            await client.ListObjectsV2Async(new ListObjectsV2Request { BucketName = bucket, MaxKeys = 1 }, ct);
        }
    }

    public async Task PutAsync(string key, byte[] content, string mediaType, CancellationToken ct)
    {
        using var stream = new MemoryStream(content, writable: false);
        await client.PutObjectAsync(new PutObjectRequest { BucketName = bucket, Key = key, InputStream = stream,
            ContentType = mediaType, UseChunkEncoding = false }, ct);
    }

    public async Task<byte[]?> GetAsync(string key, CancellationToken ct)
    {
        try
        {
            using var response = await client.GetObjectAsync(bucket, key, ct);
            using var stream = new MemoryStream();
            await response.ResponseStream.CopyToAsync(stream, ct);
            return stream.ToArray();
        }
        catch (AmazonS3Exception ex) when (ex.StatusCode == HttpStatusCode.NotFound) { return null; }
    }

    public async Task DeleteAsync(string key, CancellationToken ct) => await client.DeleteObjectAsync(bucket, key, ct);

    public async Task PurgeCompanyPrefixAsync(Guid company, CancellationToken ct)
    {
        if (company == Guid.Empty || bucket != "tonni-energia-solar")
            throw new InvalidOperationException("A exclusão definitiva usa somente o prefixo da empresa em Energia Solar.");
        var prefix = company.ToString("N") + "/";
        var configuration = await client.GetBucketVersioningAsync(new GetBucketVersioningRequest { BucketName = bucket }, ct);
        var status = configuration.VersioningConfig?.Status;
        var versioned = status == VersionStatus.Enabled || status == VersionStatus.Suspended;
        if (!versioned && status is not null && status != VersionStatus.Off)
            throw new InvalidOperationException("O armazenamento retornou uma configuração de versões desconhecida.");

        CompanyObject[] previous = [];
        while (true)
        {
            var batch = await ReadCompanyObjectsAsync(prefix, versioned, ct);
            if (batch.Length == 0) return;
            if (batch.SequenceEqual(previous) || batch.Any(item => !item.Key.StartsWith(prefix, StringComparison.Ordinal)
                || versioned && string.IsNullOrWhiteSpace(item.Version)))
                throw new InvalidOperationException("A listagem de anexos da empresa retornou chaves ou versões inválidas.");
            foreach (var item in batch)
                await client.DeleteObjectAsync(new DeleteObjectRequest { BucketName = bucket, Key = item.Key, VersionId = item.Version }, ct);
            previous = batch;
        }
    }

    private async Task<CompanyObject[]> ReadCompanyObjectsAsync(string prefix, bool versioned, CancellationToken ct)
    {
        if (versioned)
        {
            var page = await client.ListVersionsAsync(new ListVersionsRequest { BucketName = bucket, Prefix = prefix, MaxKeys = 100 }, ct);
            if (page.IsTruncated == true && page.Versions is not { Count: > 0 })
                throw new InvalidOperationException("A listagem de versões retornou uma página incompleta.");
            return (page.Versions ?? []).Select(item => new CompanyObject(item.Key, item.VersionId)).ToArray();
        }
        var objects = await client.ListObjectsV2Async(new ListObjectsV2Request { BucketName = bucket, Prefix = prefix, MaxKeys = 100 }, ct);
        if (objects.IsTruncated == true && objects.S3Objects is not { Count: > 0 })
            throw new InvalidOperationException("A listagem de anexos retornou uma página incompleta.");
        return (objects.S3Objects ?? []).Select(item => new CompanyObject(item.Key, null)).ToArray();
    }

    public void Dispose() => client.Dispose();

    private sealed record CompanyObject(string Key, string? Version);
}

public sealed class FileVerification(string? scannerHost, int scannerPort, bool requireScanner)
{
    public static string? MediaType(string name, ReadOnlySpan<byte> content)
    {
        if (content.IsEmpty) return null;
        switch (Path.GetExtension(name).ToLowerInvariant())
        {
            case ".png" when content.StartsWith(new byte[]{137,80,78,71,13,10,26,10}): return "image/png";
            case ".jpg" or ".jpeg" when content.StartsWith(new byte[]{255,216,255}): return "image/jpeg";
            case ".webp" when content.Length >= 12 && content.StartsWith("RIFF"u8) && content[8..].StartsWith("WEBP"u8): return "image/webp";
            case ".pdf" when content.StartsWith("%PDF-"u8): return "application/pdf";
            case ".txt" or ".csv":
                try
                {
                    if (new UTF8Encoding(false, true).GetString(content).Any(ch => char.IsControl(ch) && ch is not ('\n' or '\r' or '\t')))
                        return null;
                    return Path.GetExtension(name).Equals(".csv", StringComparison.OrdinalIgnoreCase) ? "text/csv" : "text/plain";
                }
                catch (DecoderFallbackException) { return null; }
            default: return null;
        }
    }

    public async Task<bool> CleanAsync(byte[] content, CancellationToken ct)
    {
        // Production fails closed when the scanner has not been configured.
        if (string.IsNullOrWhiteSpace(scannerHost)) return !requireScanner;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(12));
        var token = timeout.Token;
        using var client = new TcpClient();
        await client.ConnectAsync(scannerHost, scannerPort, token);
        using var stream = client.GetStream();
        await stream.WriteAsync("zINSTREAM\0"u8.ToArray(), token);
        var length = new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(length, content.Length);
        await stream.WriteAsync(length, token);
        await stream.WriteAsync(content, token);
        await stream.WriteAsync(new byte[4], token);
        using var response = new MemoryStream();
        var byteBuffer = new byte[1];
        while (response.Length < 1024 && await stream.ReadAsync(byteBuffer, token) > 0 && byteBuffer[0] != 0)
            response.WriteByte(byteBuffer[0]);
        return Encoding.ASCII.GetString(response.ToArray()).TrimEnd() == "stream: OK";
    }
}
