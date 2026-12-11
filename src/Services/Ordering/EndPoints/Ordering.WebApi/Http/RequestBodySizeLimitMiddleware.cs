using Microsoft.AspNetCore.Http.Metadata;

namespace Ordering.WebApi.Http;

/// <summary>
/// Enforces an endpoint's <see cref="IRequestSizeLimitMetadata"/> before the body is bound (ADR-0017 Amendment 1).
/// Kestrel applies the same limit itself, but not every server does (TestServer, some proxies in front of IIS),
/// and a limit hit while minimal APIs read the body would not reach the exception handlers. Here it always ends as
/// <see cref="BadHttpRequestException"/> with 413, which <c>BadRequestExceptionHandler</c> maps to problem+json.
/// Must run after routing, so the endpoint is known.
/// </summary>
internal sealed class RequestBodySizeLimitMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context)
    {
        var limit = context.GetEndpoint()?.Metadata.GetMetadata<IRequestSizeLimitMetadata>()?.MaxRequestBodySize;
        if (limit is null)
        {
            await next(context);
            return;
        }

        if (context.Request.ContentLength is { } declared)
        {
            if (declared > limit)
                throw TooLarge(limit.Value);
        }
        else
        {
            // Unknown length (chunked): read at most limit + 1 bytes. The cap bounds the memory used.
            context.Request.Body = await BufferUpToAsync(context.Request.Body, limit.Value, context.RequestAborted);
        }

        await next(context);
    }

    private static async Task<Stream> BufferUpToAsync(Stream body, long limit, CancellationToken cancellationToken)
    {
        var buffer = new MemoryStream();
        var chunk = new byte[16 * 1024];
        int read;
        while ((read = await body.ReadAsync(chunk, cancellationToken)) > 0)
        {
            if (buffer.Length + read > limit)
                throw TooLarge(limit);
            await buffer.WriteAsync(chunk.AsMemory(0, read), cancellationToken);
        }

        buffer.Position = 0;
        return buffer;
    }

    private static BadHttpRequestException TooLarge(long limit) =>
        new($"Request body is larger than the endpoint limit of {limit} bytes.", StatusCodes.Status413PayloadTooLarge);
}
