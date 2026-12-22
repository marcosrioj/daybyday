using System.Net;
using Amazon;
using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using Amazon.S3.Util;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Common.Infrastructure.Storage.Abstractions;

namespace DayByDay.Common.Infrastructure.Storage.S3;

// The S3 API: MinIO in the Docker installation, Amazon S3 or any compatible store elsewhere. The bucket is created on first
// use. A provider message never leaves this class, because it can name hosts and keys. Callers see storage_unavailable.
public sealed class S3ObjectStore : IObjectStore, IDisposable
{
    private readonly IAmazonS3 client;
    private readonly string bucket;
    private readonly string location;
    private readonly SemaphoreSlim creating = new(1, 1);
    private volatile bool ready;

    public S3ObjectStore(StorageOptions options)
    {
        var config = new AmazonS3Config
        {
            ForcePathStyle = options.PathStyle,
            AuthenticationRegion = options.Region,
            // MinIO and other stores do not all accept the default integrity checksums of the newest SDKs.
            RequestChecksumCalculation = RequestChecksumCalculation.WHEN_REQUIRED,
            ResponseChecksumValidation = ResponseChecksumValidation.WHEN_REQUIRED,
            MaxErrorRetry = 2,
            Timeout = TimeSpan.FromSeconds(30),
        };
        if (options.Endpoint != null)
        {
            config.ServiceURL = options.Endpoint;
        }
        else
        {
            config.RegionEndpoint = RegionEndpoint.GetBySystemName(options.Region);
        }
        client = new AmazonS3Client(new BasicAWSCredentials(options.AccessKey, options.SecretKey), config);
        bucket = options.Bucket;
        location = options.Endpoint is { } endpoint
            ? new Uri(endpoint).Authority
            : "Amazon S3 " + options.Region;
    }

    // For a test that supplies its own client.
    internal S3ObjectStore(IAmazonS3 client, string bucket)
    {
        this.client = client;
        this.bucket = bucket;
        location = "test";
    }

    private static ApiErrorException Unavailable() => new("storage_unavailable", 503);

    private static bool Missing(AmazonS3Exception error) =>
        error.StatusCode == HttpStatusCode.NotFound || error.ErrorCode is "NoSuchKey" or "NoSuchBucket";

    private async Task Ready(CancellationToken ct)
    {
        if (ready)
        {
            return;
        }
        await creating.WaitAsync(ct);
        try
        {
            if (!ready)
            {
                if (!await AmazonS3Util.DoesS3BucketExistV2Async(client, bucket))
                {
                    await client.PutBucketAsync(new PutBucketRequest { BucketName = bucket }, ct);
                }
                ready = true;
            }
        }
        finally
        {
            creating.Release();
        }
    }

    private async Task<T> Run<T>(Func<Task<T>> call, CancellationToken ct)
    {
        try
        {
            await Ready(ct);
            return await call();
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception error)
            when (error
                    is AmazonServiceException
                        or AmazonClientException
                        or HttpRequestException
                        or OperationCanceledException
                        or IOException
            )
        {
            throw Unavailable();
        }
    }

    public Task Put(string key, ReadOnlyMemory<byte> content, string? contentType, CancellationToken ct)
    {
        ObjectKeys.Checked(key);
        return Run(
            async () =>
            {
                using var body = new MemoryStream(content.ToArray(), writable: false);
                await client.PutObjectAsync(
                    new PutObjectRequest
                    {
                        BucketName = bucket,
                        Key = key,
                        InputStream = body,
                        ContentType = contentType ?? "application/octet-stream",
                        AutoCloseStream = false,
                        UseChunkEncoding = false,
                    },
                    ct
                );
                return true;
            },
            ct
        );
    }

    public Task<byte[]?> Get(string key, CancellationToken ct)
    {
        ObjectKeys.Checked(key);
        return Run<byte[]?>(
            async () =>
            {
                try
                {
                    using var response = await client.GetObjectAsync(bucket, key, ct);
                    using var buffer = new MemoryStream();
                    await response.ResponseStream.CopyToAsync(buffer, ct);
                    return buffer.ToArray();
                }
                catch (AmazonS3Exception error) when (Missing(error))
                {
                    return null;
                }
            },
            ct
        );
    }

    public Task<bool> Exists(string key, CancellationToken ct)
    {
        ObjectKeys.Checked(key);
        return Run(
            async () =>
            {
                try
                {
                    await client.GetObjectMetadataAsync(bucket, key, ct);
                    return true;
                }
                catch (AmazonS3Exception error) when (Missing(error))
                {
                    return false;
                }
            },
            ct
        );
    }

    public Task Delete(string key, CancellationToken ct)
    {
        ObjectKeys.Checked(key);
        return Run(
            async () =>
            {
                await client.DeleteObjectAsync(bucket, key, ct);
                return true;
            },
            ct
        );
    }

    public Task<StoredObject[]> List(string prefix, CancellationToken ct)
    {
        ObjectKeys.CheckedPrefix(prefix);
        return Run(
            async () =>
            {
                var found = new List<StoredObject>();
                string? token = null;
                do
                {
                    var page = await client.ListObjectsV2Async(
                        new ListObjectsV2Request
                        {
                            BucketName = bucket,
                            Prefix = prefix,
                            ContinuationToken = token,
                        },
                        ct
                    );
                    found.AddRange(
                        (page.S3Objects ?? [])
                            .Where(item => item.Key != null)
                            .Select(item => new StoredObject(
                                item.Key,
                                item.Size ?? 0,
                                new DateTimeOffset(
                                    DateTime.SpecifyKind(
                                        item.LastModified ?? DateTime.UnixEpoch,
                                        DateTimeKind.Utc
                                    )
                                )
                            ))
                    );
                    token = page.IsTruncated == true ? page.NextContinuationToken : null;
                } while (token != null);
                return found.OrderBy(item => item.Key, StringComparer.Ordinal).ToArray();
            },
            ct
        );
    }

    public async Task<int> DeletePrefix(string prefix, CancellationToken ct)
    {
        var items = await List(prefix, ct);
        foreach (var item in items)
        {
            await Delete(item.Key, ct);
        }
        return items.Length;
    }

    public async Task<StorageStatus> Status(CancellationToken ct)
    {
        try
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limit.CancelAfter(TimeSpan.FromSeconds(5));
            await Ready(limit.Token);
            return new StorageStatus("s3", location, bucket, true, null);
        }
        catch (Exception error) when (error is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            return new StorageStatus("s3", location, bucket, false, "unreachable");
        }
    }

    public void Dispose()
    {
        client.Dispose();
        creating.Dispose();
    }
}
