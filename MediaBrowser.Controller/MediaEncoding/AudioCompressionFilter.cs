using MediaBrowser.Model.Session;

namespace MediaBrowser.Controller.MediaEncoding
{
    /// <summary>
    /// Builds the ffmpeg audio filter used for dynamic range compression.
    /// </summary>
    public static class AudioCompressionFilter
    {
        /// <summary>
        /// Night preset. Compress above -36 dBFS at 16:1, then apply +18 dB makeup to bring dialogue and sustained effects close together.
        /// The loudest channel controls a shared RMS envelope so isolated effects cannot hide in a multichannel average.
        /// A lookahead limiter catches brief transients at -12 dBFS without clipping; compensate its delay to preserve audio/video sync.
        /// Keep automatic limiter makeup disabled so it does not undo the peak ceiling.
        /// </summary>
        public const string NightFilter = "acompressor=threshold=0.015625:ratio=16:attack=5:release=120:makeup=8:knee=4:link=maximum:detection=rms,alimiter=limit=0.25:attack=5:release=80:level=0:latency=1";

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
