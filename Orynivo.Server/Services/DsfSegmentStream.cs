using System.Buffers.Binary;

namespace Orynivo.Server.Services;

/// <summary>Exposes a stereo DSF segment as a seekable DSF file backed by the original payload.</summary>
internal sealed class DsfSegmentStream : Stream
{
    private const int HeaderSize = 92;
    private const int Channels = 2;
    private readonly FileStream _source;
    private readonly byte[] _header;
    private readonly byte[] _block;
    private readonly int _channelBlockSize;
    private readonly long _firstChannelByte;
    private readonly long _channelBytes;
    private long _cachedBlock = -1;
    private long _position;

    private DsfSegmentStream(FileStream source, byte[] header, int blockSize,
        long firstChannelByte, long channelBytes, long length)
    {
        _source = source;
        _header = header;
        _channelBlockSize = blockSize;
        _firstChannelByte = firstChannelByte;
        _channelBytes = channelBytes;
        _block = new byte[blockSize * Channels];
        Length = length;
    }

    /// <summary>Opens a DSF file and projects the requested time interval onto complete DSD frames.</summary>
    /// <param name="path">Physical DSF file path.</param>
    /// <param name="start">Start time in seconds.</param>
    /// <param name="end">Exclusive end time in seconds, or null for the end of the source.</param>
    /// <param name="cancellationToken">Token for cancelling header reads.</param>
    /// <returns>A stream that owns the open source file.</returns>
    internal static async Task<DsfSegmentStream> OpenAsync(
        string path, double start, double? end, CancellationToken cancellationToken)
    {
        var source = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read,
            bufferSize: 64 * 1024, FileOptions.Asynchronous);
        try
        {
            var header = new byte[HeaderSize];
            await source.ReadExactlyAsync(header, cancellationToken);
            return Create(source, header, start, end);
        }
        catch
        {
            await source.DisposeAsync();
            throw;
        }
    }

    private static DsfSegmentStream Create(FileStream source, byte[] header, double start, double? end)
    {
        if (!header.AsSpan(0, 4).SequenceEqual("DSD "u8) || Read64(header, 4) != 28 ||
            !header.AsSpan(28, 4).SequenceEqual("fmt "u8) || Read64(header, 32) != 52 ||
            Read32(header, 40) != 1 || Read32(header, 44) != 0 ||
            !header.AsSpan(80, 4).SequenceEqual("data"u8))
            throw new InvalidDataException("Invalid DSF header.");

        var rate = Read32(header, 56);
        var samples = Read64(header, 64);
        var blockSize = Read32(header, 72);
        var chunkSize = Read64(header, 84);
        if (Read32(header, 52) != Channels || Read32(header, 60) is not (1 or 8) ||
            rate <= 0 || rate % 32 != 0 || blockSize != 4096 ||
            samples <= 0 || chunkSize < 12 || chunkSize - 12 > source.Length - HeaderSize ||
            samples / (blockSize * 8L) + (samples % (blockSize * 8L) == 0 ? 0 : 1)
                > (chunkSize - 12) / (blockSize * Channels))
            throw new InvalidDataException("Unsupported or truncated DSF source.");

        var firstFrame = GetFrame(start, rate, samples);
        var endFrame = end.HasValue ? GetFrame(end.Value, rate, samples) : samples / 32;
        if (endFrame <= firstFrame)
            throw new InvalidDataException("Invalid DSF segment boundaries.");

        var channelBytes = (endFrame - firstFrame) * 4;
        var blocks = (channelBytes + blockSize - 1) / blockSize;
        var dataLength = blocks * blockSize * Channels;
        var length = HeaderSize + dataLength;
        Write64(header, 12, length);
        Write64(header, 20, 0);
        Write64(header, 64, channelBytes * 8);
        Write64(header, 84, dataLength + 12);
        return new DsfSegmentStream(source, header, blockSize, firstFrame * 4, channelBytes, length);
    }

    private static long GetFrame(double seconds, int rate, long samples)
    {
        if (!double.IsFinite(seconds) || seconds < 0)
            throw new InvalidDataException("Invalid DSF segment time.");
        return (long)Math.Min(samples / 32, Math.Round(seconds * (rate / 32)));
    }

    private static int Read32(byte[] bytes, int offset) =>
        BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(offset, 4));

    private static long Read64(byte[] bytes, int offset) =>
        BinaryPrimitives.ReadInt64LittleEndian(bytes.AsSpan(offset, 8));

    private static void Write64(byte[] bytes, int offset, long value) =>
        BinaryPrimitives.WriteInt64LittleEndian(bytes.AsSpan(offset, 8), value);

    /// <inheritdoc/>
    public override bool CanRead => true;

    /// <inheritdoc/>
    public override bool CanSeek => true;

    /// <inheritdoc/>
    public override bool CanWrite => false;

    /// <inheritdoc/>
    public override long Length { get; }

    /// <inheritdoc/>
    public override long Position
    {
        get => _position;
        set
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            _position = value;
        }
    }

    /// <inheritdoc/>
    public override long Seek(long offset, SeekOrigin origin)
    {
        var position = checked(offset + (origin switch
        {
            SeekOrigin.Begin => 0,
            SeekOrigin.Current => Position,
            SeekOrigin.End => Length,
            _ => throw new ArgumentOutOfRangeException(nameof(origin))
        }));
        return Position = position;
    }

    /// <inheritdoc/>
    public override int Read(byte[] buffer, int offset, int count) =>
        ReadAsync(buffer.AsMemory(offset, count)).AsTask().GetAwaiter().GetResult();

    /// <inheritdoc/>
    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    /// <inheritdoc/>
    public override async ValueTask<int> ReadAsync(
        Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var count = (int)Math.Min(buffer.Length, Math.Max(0, Length - Position));
        var written = 0;
        while (written < count)
        {
            if (Position < HeaderSize)
            {
                var headerBytes = (int)Math.Min(count - written, HeaderSize - Position);
                _header.AsMemory((int)Position, headerBytes).CopyTo(buffer[written..]);
                Position += headerBytes;
                written += headerBytes;
                continue;
            }

            var dataOffset = Position - HeaderSize;
            var block = dataOffset / _block.Length;
            var offset = (int)(dataOffset % _block.Length);
            if (block != _cachedBlock)
                await ReadBlockAsync(block, cancellationToken);
            var length = Math.Min(count - written, _block.Length - offset);
            _block.AsMemory(offset, length).CopyTo(buffer[written..]);
            written += length;
            Position += length;
        }

        return written;
    }

    private async Task ReadBlockAsync(long block, CancellationToken cancellationToken)
    {
        _cachedBlock = -1;
        Array.Clear(_block);
        var channelStart = block * _channelBlockSize;
        var count = (int)Math.Min(_channelBlockSize, _channelBytes - channelStart);
        for (var channel = 0; channel < Channels; channel++)
        {
            var copied = 0;
            while (copied < count)
            {
                var sourceByte = _firstChannelByte + channelStart + copied;
                var sourceBlock = sourceByte / _channelBlockSize;
                var offset = (int)(sourceByte % _channelBlockSize);
                var length = Math.Min(count - copied, _channelBlockSize - offset);
                _source.Position = HeaderSize + (sourceBlock * Channels + channel) * _channelBlockSize + offset;
                await _source.ReadExactlyAsync(
                    _block.AsMemory(channel * _channelBlockSize + copied, length), cancellationToken);
                copied += length;
            }
        }

        _cachedBlock = block;
    }

    /// <inheritdoc/>
    public override void Flush() { }

    /// <inheritdoc/>
    public override void SetLength(long value) => throw new NotSupportedException();

    /// <inheritdoc/>
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (disposing) _source.Dispose();
        base.Dispose(disposing);
    }
}
