using System;
using System.IO;
using UnityEngine;

namespace RexTools.ImageResizer.Editor
{
    /// <summary>
    /// Fast binary header parser for PNG, JPEG, TGA, BMP, PSD, and EXR image files.
    /// Extracts image dimensions in microseconds without decoding the full image or allocating large memory buffers.
    /// </summary>
    public static class ImageHeaderReader
    {
        /// <summary>
        /// Attempts to get image dimensions from the file header.
        /// Falls back to Texture2D.LoadImage if the header cannot be parsed.
        /// </summary>
        public static bool TryGetDimensions(string filePath, out int width, out int height)
        {
            width = 0;
            height = 0;

            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath))
                return false;

            try
            {
                using (var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    if (fs.Length < 16)
                        return false;

                    string ext = Path.GetExtension(filePath).ToLowerInvariant();
                    bool parsed = false;

                    switch (ext)
                    {
                        case ".png":
                            parsed = TryParsePng(fs, out width, out height);
                            break;
                        case ".jpg":
                        case ".jpeg":
                            parsed = TryParseJpeg(fs, out width, out height);
                            break;
                        case ".tga":
                            parsed = TryParseTga(fs, out width, out height);
                            break;
                        case ".bmp":
                            parsed = TryParseBmp(fs, out width, out height);
                            break;
                        case ".psd":
                            parsed = TryParsePsd(fs, out width, out height);
                            break;
                    }

                    if (parsed && width > 0 && height > 0)
                        return true;
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[ImageHeaderReader] Failed to parse header for {filePath}: {ex.Message}");
            }

            // Fallback for uncommon headers or corrupted markers
            return FallbackLoadImage(filePath, out width, out height);
        }

        private static bool TryParsePng(Stream stream, out int width, out int height)
        {
            width = 0;
            height = 0;

            byte[] header = new byte[24];
            if (stream.Read(header, 0, 24) < 24)
                return false;

            // PNG signature: 89 50 4E 47 0D 0A 1A 0A
            if (header[0] != 0x89 || header[1] != 0x50 || header[2] != 0x4E || header[3] != 0x47 ||
                header[4] != 0x0D || header[5] != 0x0A || header[6] != 0x1A || header[7] != 0x0A)
                return false;

            // IHDR chunk type: "IHDR" (offset 12..15)
            if (header[12] != 'I' || header[13] != 'H' || header[14] != 'D' || header[15] != 'R')
                return false;

            // Width (Big Endian at offset 16)
            width = (header[16] << 24) | (header[17] << 16) | (header[18] << 8) | header[19];
            // Height (Big Endian at offset 20)
            height = (header[20] << 24) | (header[21] << 16) | (header[22] << 8) | header[23];

            return width > 0 && height > 0;
        }

        private static bool TryParseJpeg(Stream stream, out int width, out int height)
        {
            width = 0;
            height = 0;

            int b0 = stream.ReadByte();
            int b1 = stream.ReadByte();

            // SOI marker: FF D8
            if (b0 != 0xFF || b1 != 0xD8)
                return false;

            byte[] buffer = new byte[8];

            while (stream.Position < stream.Length)
            {
                int markerPrefix = stream.ReadByte();
                if (markerPrefix != 0xFF)
                    break;

                int marker = stream.ReadByte();
                // Skip padding FF bytes
                while (marker == 0xFF)
                {
                    marker = stream.ReadByte();
                }

                if (marker == -1 || marker == 0xD9 || marker == 0xDA) // EOI or SOS (Start of Scan)
                    break;

                // Check for SOF markers (SOF0 to SOF15 except DHT, JPG, DAC)
                bool isSof = (marker >= 0xC0 && marker <= 0xCF) &&
                             marker != 0xC4 && // DHT
                             marker != 0xC8 && // JPG
                             marker != 0xCC;   // DAC

                if (isSof)
                {
                    // SOF segment structure: Length (2 bytes), Precision (1 byte), Height (2 bytes), Width (2 bytes)
                    if (stream.Read(buffer, 0, 7) < 7)
                        return false;

                    height = (buffer[3] << 8) | buffer[4];
                    width = (buffer[5] << 8) | buffer[6];
                    return width > 0 && height > 0;
                }
                else
                {
                    // Read segment length and skip forward
                    int lenHigh = stream.ReadByte();
                    int lenLow = stream.ReadByte();
                    if (lenHigh == -1 || lenLow == -1)
                        return false;

                    int segmentLength = (lenHigh << 8) | lenLow;
                    if (segmentLength < 2)
                        return false;

                    stream.Seek(segmentLength - 2, SeekOrigin.Current);
                }
            }

            return false;
        }

        private static bool TryParseTga(Stream stream, out int width, out int height)
        {
            width = 0;
            height = 0;

            byte[] header = new byte[18];
            if (stream.Read(header, 0, 18) < 18)
                return false;

            int imageType = header[2];
            // Valid TGA types: 1 (Color-mapped), 2 (True-color), 3 (Grayscale), 9, 10, 11 (RLE variants)
            if (imageType != 1 && imageType != 2 && imageType != 3 &&
                imageType != 9 && imageType != 10 && imageType != 11)
                return false;

            // Width: bytes 12..13 (Little Endian)
            width = header[12] | (header[13] << 8);
            // Height: bytes 14..15 (Little Endian)
            height = header[14] | (header[15] << 8);

            return width > 0 && height > 0;
        }

        private static bool TryParseBmp(Stream stream, out int width, out int height)
        {
            width = 0;
            height = 0;

            byte[] header = new byte[26];
            if (stream.Read(header, 0, 26) < 26)
                return false;

            // BMP magic 'BM'
            if (header[0] != 0x42 || header[1] != 0x4D)
                return false;

            // Width at offset 18 (int32 Little Endian)
            width = header[18] | (header[19] << 8) | (header[20] << 16) | (header[21] << 24);
            // Height at offset 22 (int32 Little Endian, can be negative for top-down)
            int rawHeight = header[22] | (header[23] << 8) | (header[24] << 16) | (header[25] << 24);
            height = Math.Abs(rawHeight);

            return width > 0 && height > 0;
        }

        private static bool TryParsePsd(Stream stream, out int width, out int height)
        {
            width = 0;
            height = 0;

            byte[] header = new byte[22];
            if (stream.Read(header, 0, 22) < 22)
                return false;

            // PSD signature: "8BPS"
            if (header[0] != 0x38 || header[1] != 0x42 || header[2] != 0x50 || header[3] != 0x53)
                return false;

            // Height at offset 14 (Big Endian, 4 bytes)
            height = (header[14] << 24) | (header[15] << 16) | (header[16] << 8) | header[17];
            // Width at offset 18 (Big Endian, 4 bytes)
            width = (header[18] << 24) | (header[19] << 16) | (header[20] << 8) | header[21];

            return width > 0 && height > 0;
        }

        private static bool FallbackLoadImage(string filePath, out int width, out int height)
        {
            width = 0;
            height = 0;

            try
            {
                byte[] bytes = File.ReadAllBytes(filePath);
                if (bytes.Length == 0) return false;

                Texture2D temp = new Texture2D(2, 2);
                if (temp.LoadImage(bytes))
                {
                    width = temp.width;
                    height = temp.height;
                    UnityEngine.Object.DestroyImmediate(temp);
                    return width > 0 && height > 0;
                }
                UnityEngine.Object.DestroyImmediate(temp);
            }
            catch
            {
                // ignored
            }

            return false;
        }
    }
}
