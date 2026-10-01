using MediaBrowser.Model.Session;

namespace MediaBrowser.Controller.MediaEncoding
{
    /// <summary>
    /// Builds the ffmpeg audio filter used for dynamic range compression.
    /// </summary>
    public static class AudioCompressionFilter
    {
        /// <summary>
        /// Night preset. A 100ms frame and a 3-frame window keep lookahead around 100ms.
        /// Channels are coupled so the surround balance stays intact, and the limiter catches peaks inside that window.
        /// </summary>
        public const string NightFilter = "dynaudnorm=framelen=100:gausssize=3:peak=0.71:maxgain=8:compress=12:coupling=1,alimiter=limit=0.89:attack=5:level=0";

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
