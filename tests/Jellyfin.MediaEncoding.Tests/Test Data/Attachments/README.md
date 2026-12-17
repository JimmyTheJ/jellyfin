`cover-and-font.mkv` is a synthetic Matroska fixture with a 32x32 MPEG-4 video,
an AAC tone, an ASS subtitle, a one-pixel PNG cover named `TAG.png` at stream 3,
and a `Test.ttf` attachment at stream 4. The font attachment contains the text
`Jellyfin attachment extraction regression fixture` followed by a newline;
it verifies byte extraction and is not intended for font rendering.

FFmpeg exposes the PNG as an attached picture with no extradata, so dumping it
with `-dump_attachment:3` creates no file. Bulk subtitle-font extraction must
skip the picture while still extracting stream 4.
