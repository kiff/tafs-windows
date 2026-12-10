using System.Net;
using Tafs.Core.Coach;
using Tafs.Core.Files;

namespace Tafs.Core.Tests.Files;

/// <summary>
/// A file's or a picture's bytes, read bare from the address tafs cloud gave (docs/taf.md, the whole card and a sent file):
/// never more than the most a sent file may weigh, whatever the answer says or sends.
/// </summary>
[Part("record")]
public class BareReadTests
{
    static readonly Uri Address = new("https://s3.test/delivered/fil_1?signed");

    /// <summary>Answers every request with <see cref="Answer"/>, and keeps what was asked.</summary>
    sealed class Storage(Func<HttpResponseMessage> answer) : HttpMessageHandler
    {
        public readonly List<HttpRequestMessage> Asked = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel)
        {
            Asked.Add(request);
            return Task.FromResult(answer());
        }
    }

    /// <summary>A body that counts what's read of it, of <c>length</c> bytes, its length unknown to the reader.</summary>
    sealed class Counted(long length) : Stream
    {
        public long Taken;
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => Taken; set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override int Read(byte[] buffer, int offset, int count)
        {
            var n = (int)Math.Min(count, length - Taken);
            Array.Fill(buffer, (byte)'x', offset, n);
            Taken += n;
            return n;
        }
    }

    /// <summary>A body whose first bytes come and then nothing more, ever, until the read is given up.</summary>
    sealed class Trickle : Stream
    {
        bool sent;
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => 0; set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancel = default)
        {
            if (!sent) { sent = true; buffer.Span[0] = 1; return 1; }
            await Task.Delay(Timeout.Infinite, cancel);
            return 0;
        }
    }

    static HttpResponseMessage Sent(Stream body, long? said = null)
    {
        var content = new StreamContent(body);
        content.Headers.ContentLength = said;
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
    }

    static Task<byte[]?> Read(HttpMessageHandler storage, long most = Attachments.MostDownloaded) =>
        DeliveredFiles.ReadBareAsync(new HttpClient(storage), Address, most);

    [Fact]
    public void The_most_is_what_a_sent_file_may_weigh()
    {
        // The largest kind tafs takes is a PDF, at 25 MB; the most read is that and a margin, as a sent file's download.
        Assert.Equal(25 << 20, FilePrep.Limits.Values.Max());
        Assert.Equal(25 << 20, FilePrep.Limits["application/pdf"]);
        Assert.Equal(26L << 20, Attachments.MostDownloaded);
    }

    [Fact]
    public async Task A_body_of_exactly_the_most_is_read_whole()
    {
        var body = new Counted(1000);
        var got = await Read(new Storage(() => Sent(body)), most: 1000);
        Assert.Equal(1000, got?.Length);
        Assert.Equal(1000, body.Taken);
    }

    [Fact]
    public async Task An_answer_that_says_it_is_longer_is_never_read()
    {
        var body = new Counted(1001);
        Assert.Null(await Read(new Storage(() => Sent(body, said: 1001)), most: 1000));
        Assert.Equal(0, body.Taken);
    }

    [Fact]
    public async Task A_body_that_turns_out_longer_stops_at_the_most()
    {
        // No length said, and far more sent than a file may weigh: it reads as none, and stops a buffer past the most.
        var body = new Counted(Attachments.MostDownloaded * 4);
        Assert.Null(await Read(new Storage(() => Sent(body))));
        Assert.InRange(body.Taken, Attachments.MostDownloaded, Attachments.MostDownloaded + 81920);
    }

    [Fact]
    public async Task A_body_that_trickles_in_keeps_the_client_s_time_limit()
    {
        var client = new HttpClient(new Storage(() => Sent(new Trickle()))) { Timeout = TimeSpan.FromMilliseconds(300) };
        var read = DeliveredFiles.ReadBareAsync(client, Address, Attachments.MostDownloaded);
        Assert.Same(read, await Task.WhenAny(read, Task.Delay(TimeSpan.FromSeconds(20))));
        Assert.Null(await read);
    }

    [Fact]
    public async Task A_refusal_or_a_failure_reads_as_none()
    {
        Assert.Null(await Read(new Storage(() => new HttpResponseMessage(HttpStatusCode.Forbidden) { Content = new StringContent("denied") })));
        Assert.Null(await Read(new Storage(() => new HttpResponseMessage(HttpStatusCode.Found) { Content = new StringContent("") })));
        Assert.Null(await Read(new Storage(() => throw new HttpRequestException("unreached"))));
    }

    [Fact]
    public async Task It_goes_bare_and_nothing_is_cached()
    {
        var storage = new Storage(() => Sent(new MemoryStream([1, 2, 3])));
        Assert.Equal(new byte[] { 1, 2, 3 }, await Read(storage));
        var asked = Assert.Single(storage.Asked);
        Assert.Equal((HttpMethod.Get, Address), (asked.Method, asked.RequestUri));
        Assert.Null(asked.Headers.Authorization);
        Assert.False(asked.Headers.Contains("Cookie"));
        Assert.True(asked.Headers.CacheControl is { NoStore: true, NoCache: true });
    }
}
