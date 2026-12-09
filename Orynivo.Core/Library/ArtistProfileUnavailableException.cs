namespace Orynivo.Library;

/// <summary>
/// Signals that an artist-profile provider could not be reached or returned a
/// temporary failure. Callers should preserve cached profile data and report the
/// condition as retryable instead of treating it as a definitive empty result.
/// </summary>
public sealed class ArtistProfileUnavailableException : Exception
{
    /// <summary>Initializes a new instance of the <see cref="ArtistProfileUnavailableException"/> class.</summary>
    public ArtistProfileUnavailableException()
    {
    }

    /// <summary>Initializes a new instance of the <see cref="ArtistProfileUnavailableException"/> class.</summary>
    /// <param name="message">Provider-neutral failure description.</param>
    public ArtistProfileUnavailableException(string message)
        : base(message)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="ArtistProfileUnavailableException"/> class.</summary>
    /// <param name="message">Provider-neutral failure description.</param>
    /// <param name="innerException">Original transport or payload failure.</param>
    public ArtistProfileUnavailableException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
