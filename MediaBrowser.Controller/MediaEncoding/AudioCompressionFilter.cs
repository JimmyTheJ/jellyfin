using MediaBrowser.Model.Session;

namespace MediaBrowser.Controller.MediaEncoding
{
    /// <summary>
    /// Builds the ffmpeg audio filter used for dynamic range compression.
    /// </summary>
    public static class AudioCompressionFilter
    {
        /// <summary>
        /// Level sustained passages starting near -50 dBFS, with up to 24 dB of gain for quiet dialogue.
        /// A shared, slower RMS envelope lets syllables through without shifting the surround image.
        /// The delay-compensated lookahead limiter catches sudden effects at -17 dBFS without auto makeup.
        /// </summary>
        public const string NightFilter = "acompressor=threshold=0.003:ratio=10:attack=300:release=320:makeup=16.5:knee=4:link=maximum:detection=rms,alimiter=limit=0.14:attack=10:release=120:level=0:latency=1";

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
