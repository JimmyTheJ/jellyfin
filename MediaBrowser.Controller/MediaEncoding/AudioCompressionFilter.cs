using MediaBrowser.Model.Session;

namespace MediaBrowser.Controller.MediaEncoding
{
    /// <summary>
    /// Builds the ffmpeg audio filter used for dynamic range compression.
    /// </summary>
    public static class AudioCompressionFilter
    {
        /// <summary>
        /// Night preset. Use a soft knee around -26 dBFS and +9.5 dB of fixed makeup to preserve the balance of quieter sounds.
        /// The loudest channel controls a shared RMS envelope, with fast gain reduction for loud effects.
        /// A lookahead limiter caps short peaks at about -17 dBFS, with delay compensation for audio/video sync.
        /// Disable automatic limiter makeup to preserve that ceiling.
        /// </summary>
        public const string NightFilter = "acompressor=threshold=0.052:ratio=10:attack=1:release=70:makeup=3:knee=2:link=maximum:detection=rms,alimiter=limit=0.14:attack=5:release=45:level=0:latency=1";

        /// <summary>
        /// Gets the filter chain for <paramref name="mode"/>, or <c>null</c> when compression is off.
        /// </summary>
        /// <param name="mode">The requested compression mode.</param>
        /// <returns>The ffmpeg filter chain, or <c>null</c>.</returns>
        public static string? GetFilter(AudioCompressionMode mode)
        {
            return mode == AudioCompressionMode.Night ? NightFilter : null;
        }
    }
}
