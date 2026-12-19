namespace MediaBrowser.Model.Session;

/// <summary>
/// Client audio normalization modes that may be changed during remote playback.
/// </summary>
public enum AudioNormalizationMode
{
    /// <summary>Normalization disabled.</summary>
    Off,

    /// <summary>Light normalization.</summary>
    Light,

    /// <summary>TV and movie normalization.</summary>
    TvMovies,

    /// <summary>Night mode dynamic range compression.</summary>
    Night
}
