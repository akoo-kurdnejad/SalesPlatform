namespace Ordering.WebApi.Tests.Http;

/// <summary>A stream without a length, so HttpClient cannot send a Content-Length and sends the body chunked.</summary>
internal sealed class NonSeekableStream(byte[] data) : MemoryStream(data)
{
    public override bool CanSeek => false;

    public override long Length => throw new NotSupportedException();
}
