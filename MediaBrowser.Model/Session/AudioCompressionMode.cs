namespace MediaBrowser.Model.Session
{
    /// <summary>
    /// Dynamic range compression applied by the server while it encodes audio.
    /// </summary>
    public enum AudioCompressionMode
    {
        /// <summary>
        /// Leave the soundtrack's dynamics unchanged.
        /// </summary>
        None = 0,

        /// <summary>
        /// Lower loud peaks and raise quiet passages so dialogue stays audible at a lower volume.
        /// </summary>
        Night = 1
    }
}
