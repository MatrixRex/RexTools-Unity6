using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace RexTools.ImageResizer.Editor
{
    public enum CheckTargetMode
    {
        DefaultMaxSize,
        ActivePlatformOverride
    }

    public class ResizeOptions
    {
        public bool CreateBackup = true;
        public string BackupDirectory = "";
        public int JpegQuality = 100;
        public bool RoundToPowerOfTwo = false;
        public bool SyncImporterSettings = true;
    }

    public class ResizeResult
    {
        public bool Success;
        public string Message;
        public long OldSizeBytes;
        public long NewSizeBytes;
        public int NewWidth;
        public int NewHeight;
    }

    /// <summary>
    /// Core engine for scanning texture folders, analyzing import settings vs disk dimensions,
    /// and executing high-fidelity GPU downsampling to shrink master image files.
    /// </summary>
    public static class ImageResizerCore
    {
        private static readonly HashSet<string> SupportedExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".png", ".jpg", ".jpeg", ".tga", ".bmp", ".tif", ".tiff", ".exr", ".psd"
        };

        /// <summary>
        /// Scans a folder for image assets, reading their physical dimensions and comparing them against TextureImporter max size.
        /// </summary>
        public static List<ImageResizerItem> ScanFolder(
            string folderPath,
            bool recursive = true,
            CheckTargetMode targetMode = CheckTargetMode.DefaultMaxSize,
            bool roundToPowerOfTwo = false,
            Action<string, float> progressCallback = null)
        {
            var results = new List<ImageResizerItem>();

            if (string.IsNullOrEmpty(folderPath))
                return results;

            string fullDiskFolder = ResolveDiskPath(folderPath);
            if (!Directory.Exists(fullDiskFolder))
                return results;

            var searchOption = recursive ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly;
            string[] allFiles;

            try
            {
                allFiles = Directory.GetFiles(fullDiskFolder, "*.*", searchOption);
            }
            catch (Exception ex)
            {
                Debug.LogError($"[ImageResizer] Error scanning directory {fullDiskFolder}: {ex.Message}");
                return results;
            }

            var imageFiles = allFiles
                .Where(f => SupportedExtensions.Contains(Path.GetExtension(f)))
                .ToArray();

            int total = imageFiles.Length;

            for (int i = 0; i < total; i++)
            {
                string file = imageFiles[i];
                string fileName = Path.GetFileName(file);
                progressCallback?.Invoke($"Analyzing {fileName} ({i + 1}/{total})...", (float)i / Mathf.Max(1, total));

                string assetPath = ResolveAssetPath(file);
                if (string.IsNullOrEmpty(assetPath))
                    continue;

                var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
                if (importer == null)
                    continue;

                if (!ImageHeaderReader.TryGetDimensions(file, out int srcWidth, out int srcHeight))
                    continue;

                int maxImportSize = GetEffectiveMaxSize(importer, targetMode);
                int maxDim = Mathf.Max(srcWidth, srcHeight);
                bool isOversized = maxDim > maxImportSize;

                int targetW = srcWidth;
                int targetH = srcHeight;

                if (isOversized)
                {
                    float scale = (float)maxImportSize / maxDim;
                    targetW = Mathf.Max(1, Mathf.RoundToInt(srcWidth * scale));
                    targetH = Mathf.Max(1, Mathf.RoundToInt(srcHeight * scale));

                    if (roundToPowerOfTwo)
                    {
                        targetW = Mathf.ClosestPowerOfTwo(targetW);
                        targetH = Mathf.ClosestPowerOfTwo(targetH);
                    }
                }

                long fileSizeBytes = 0;
                try
                {
                    fileSizeBytes = new FileInfo(file).Length;
                }
                catch
                {
                    // ignored
                }

                var item = new ImageResizerItem
                {
                    AssetPath = assetPath,
                    FullDiskPath = file.Replace('\\', '/'),
                    FileName = fileName,
                    Extension = Path.GetExtension(file).ToLowerInvariant(),
                    FileSizeBytes = fileSizeBytes,
                    SourceWidth = srcWidth,
                    SourceHeight = srcHeight,
                    MaxImportSize = maxImportSize,
                    TargetWidth = targetW,
                    TargetHeight = targetH,
                    IsOversized = isOversized,
                    IsSelected = isOversized, // Auto-select oversized items
                    Status = isOversized ? ResizerItemStatus.Oversized : ResizerItemStatus.Optimal,
                    StatusMessage = isOversized ? "Needs Resize" : "Optimal"
                };

                results.Add(item);
            }

            return results;
        }

        /// <summary>
        /// Resizes a single image file on disk to its target resolution and re-imports the asset.
        /// </summary>
        public static ResizeResult ResizeImage(ImageResizerItem item, ResizeOptions options)
        {
            var result = new ResizeResult
            {
                OldSizeBytes = item.FileSizeBytes,
                NewWidth = item.TargetWidth,
                NewHeight = item.TargetHeight
            };

            if (!File.Exists(item.FullDiskPath))
            {
                result.Success = false;
                result.Message = "File does not exist on disk.";
                return result;
            }

            TextureImporter importer = AssetImporter.GetAtPath(item.AssetPath) as TextureImporter;
            if (importer == null)
            {
                result.Success = false;
                result.Message = "TextureImporter could not be loaded.";
                return result;
            }

            // 1. Create backup if enabled
            if (options.CreateBackup)
            {
                try
                {
                    string backupDir = string.IsNullOrEmpty(options.BackupDirectory)
                        ? Path.Combine(Directory.GetCurrentDirectory(), "TextureBackups", DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss"))
                        : options.BackupDirectory;

                    string relativeToProject = item.AssetPath;
                    string backupFile = Path.Combine(backupDir, relativeToProject);
                    string backupFileDir = Path.GetDirectoryName(backupFile);

                    if (!string.IsNullOrEmpty(backupFileDir) && !Directory.Exists(backupFileDir))
                        Directory.CreateDirectory(backupFileDir);

                    File.Copy(item.FullDiskPath, backupFile, true);
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[ImageResizer] Failed to create backup for {item.FileName}: {ex.Message}");
                }
            }

            // 2. Load the uncompressed master image from disk
            Texture2D sourceTex = LoadMasterTexture(item.FullDiskPath, item.AssetPath);
            if (sourceTex == null)
            {
                result.Success = false;
                result.Message = "Failed to decode original image file.";
                return result;
            }

            Texture2D resizedTex = null;
            try
            {
                // 3. Determine color space (preserve linear normal maps / masks)
                bool isLinear = !importer.sRGBTexture || importer.textureType == TextureImporterType.NormalMap;

                // 4. Perform high-fidelity GPU downsampling with bilinear filtering
                resizedTex = ResizeTextureGPU(sourceTex, item.TargetWidth, item.TargetHeight, isLinear);
                if (resizedTex == null)
                {
                    result.Success = false;
                    result.Message = "GPU resize operation failed.";
                    return result;
                }

                // 5. Encode to appropriate file format
                byte[] encodedBytes = EncodeTexture(resizedTex, item.Extension, options.JpegQuality);
                if (encodedBytes == null || encodedBytes.Length == 0)
                {
                    result.Success = false;
                    result.Message = $"Encoding to format {item.Extension} failed.";
                    return result;
                }

                // 6. Remove read-only attribute if present and overwrite on disk
                var attrs = File.GetAttributes(item.FullDiskPath);
                if ((attrs & FileAttributes.ReadOnly) != 0)
                {
                    File.SetAttributes(item.FullDiskPath, attrs & ~FileAttributes.ReadOnly);
                }

                File.WriteAllBytes(item.FullDiskPath, encodedBytes);

                // 7. Update file sizes and sync importer settings if requested
                long newSize = new FileInfo(item.FullDiskPath).Length;
                result.NewSizeBytes = newSize;
                result.Success = true;
                result.Message = $"Resized to {item.TargetWidth}×{item.TargetHeight} ({EditorUtility.FormatBytes(item.FileSizeBytes)} → {EditorUtility.FormatBytes(newSize)})";

                if (options.SyncImporterSettings)
                {
                    int newMax = Mathf.Max(item.TargetWidth, item.TargetHeight);
                    importer.maxTextureSize = newMax;
                }
            }
            catch (Exception ex)
            {
                result.Success = false;
                result.Message = $"Resize error: {ex.Message}";
            }
            finally
            {
                if (sourceTex != null) UnityEngine.Object.DestroyImmediate(sourceTex);
                if (resizedTex != null) UnityEngine.Object.DestroyImmediate(resizedTex);
            }

            return result;
        }

        /// <summary>
        /// Executes batch resizing on multiple items with progress reporting and cancellation support.
        /// </summary>
        public static void BatchResize(
            List<ImageResizerItem> itemsToResize,
            ResizeOptions options,
            Action<int, int, ImageResizerItem, ResizeResult> onItemCompleted,
            Func<bool> isCanceled = null)
        {
            if (itemsToResize == null || itemsToResize.Count == 0)
                return;

            int total = itemsToResize.Count;
            var processedAssetPaths = new List<string>();

            // Setup default backup dir for the batch once
            if (options.CreateBackup && string.IsNullOrEmpty(options.BackupDirectory))
            {
                options.BackupDirectory = Path.Combine(Directory.GetCurrentDirectory(), "TextureBackups", DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss"));
            }

            AssetDatabase.StartAssetEditing();
            try
            {
                for (int i = 0; i < total; i++)
                {
                    if (isCanceled != null && isCanceled())
                        break;

                    var item = itemsToResize[i];
                    item.Status = ResizerItemStatus.Resizing;

                    var res = ResizeImage(item, options);
                    if (res.Success)
                    {
                        item.Status = ResizerItemStatus.Success;
                        item.StatusMessage = "Done";
                        item.NewFileSizeBytes = res.NewSizeBytes;
                        item.SourceWidth = item.TargetWidth;
                        item.SourceHeight = item.TargetHeight;
                        item.IsOversized = false;
                        processedAssetPaths.Add(item.AssetPath);
                    }
                    else
                    {
                        item.Status = ResizerItemStatus.Failed;
                        item.StatusMessage = res.Message;
                    }

                    onItemCompleted?.Invoke(i + 1, total, item, res);
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }

            // Force refresh of modified assets
            foreach (var path in processedAssetPaths)
            {
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            }
            AssetDatabase.Refresh();
        }

        /// <summary>
        /// Reads the effective max texture size from TextureImporter according to chosen target mode.
        /// </summary>
        public static int GetEffectiveMaxSize(TextureImporter importer, CheckTargetMode mode)
        {
            if (mode == CheckTargetMode.ActivePlatformOverride)
            {
                string platform = EditorUserBuildSettings.activeBuildTarget.ToString();
                var platformSettings = importer.GetPlatformTextureSettings(platform);
                if (platformSettings.overridden)
                    return platformSettings.maxTextureSize;
            }

            return importer.maxTextureSize;
        }

        /// <summary>
        /// Loads uncompressed original texture pixels into memory directly from disk without asset importer downscaling.
        /// </summary>
        private static Texture2D LoadMasterTexture(string fullDiskPath, string assetPath)
        {
            string ext = Path.GetExtension(fullDiskPath).ToLowerInvariant();

            try
            {
                byte[] bytes = File.ReadAllBytes(fullDiskPath);

                // PNG, JPG, EXR can be directly loaded via ImageConversion into Texture2D
                if (ext == ".png" || ext == ".jpg" || ext == ".jpeg" || ext == ".exr")
                {
                    var tex = new Texture2D(2, 2);
                    if (tex.LoadImage(bytes))
                        return tex;
                    UnityEngine.Object.DestroyImmediate(tex);
                }
                else if (ext == ".tga")
                {
                    var tgaTex = LoadTga(bytes);
                    if (tgaTex != null)
                        return tgaTex;
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[ImageResizer] Direct file decode failed for {fullDiskPath}: {ex.Message}. Attempting asset fallback...");
            }

            // Fallback: Make readable copy from Unity's imported texture asset
            var importedTex = AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
            if (importedTex != null)
            {
                return MakeReadableCopy(importedTex);
            }

            return null;
        }

        /// <summary>
        /// GPU-accelerated texture resize preserving aspect ratio, sRGB/Linear color space, and alpha channels.
        /// </summary>
        public static Texture2D ResizeTextureGPU(Texture2D source, int targetWidth, int targetHeight, bool isLinear)
        {
            RenderTextureReadWrite rw = isLinear ? RenderTextureReadWrite.Linear : RenderTextureReadWrite.sRGB;
            RenderTexture rt = RenderTexture.GetTemporary(targetWidth, targetHeight, 0, RenderTextureFormat.ARGB32, rw);
            rt.filterMode = FilterMode.Bilinear;

            RenderTexture prev = RenderTexture.active;
            RenderTexture.active = rt;

            source.filterMode = FilterMode.Bilinear;
            Graphics.Blit(source, rt);

            Texture2D result = new Texture2D(targetWidth, targetHeight, TextureFormat.RGBA32, false, isLinear);
            result.ReadPixels(new Rect(0, 0, targetWidth, targetHeight), 0, 0);
            result.Apply();

            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(rt);
            return result;
        }

        /// <summary>
        /// Encodes a Texture2D to raw bytes based on file extension.
        /// </summary>
        private static byte[] EncodeTexture(Texture2D tex, string extension, int jpegQuality)
        {
            switch (extension)
            {
                case ".png":
                    return tex.EncodeToPNG();
                case ".jpg":
                case ".jpeg":
                    return tex.EncodeToJPG(Mathf.Clamp(jpegQuality, 1, 100));
                case ".tga":
                    return EncodeTga(tex);
                case ".exr":
                    return tex.EncodeToEXR(Texture2D.EXRFlags.CompressZIP);
                default:
                    return tex.EncodeToPNG();
            }
        }

        /// <summary>
        /// Encodes a Texture2D to a 32-bit uncompressed TGA byte buffer.
        /// </summary>
        public static byte[] EncodeTga(Texture2D tex)
        {
            int w = tex.width;
            int h = tex.height;
            Color32[] pixels = tex.GetPixels32();
            byte[] bytes = new byte[18 + w * h * 4];

            // TGA Header (18 bytes)
            bytes[2] = 2; // Uncompressed True-color
            bytes[12] = (byte)(w & 0xFF);
            bytes[13] = (byte)((w >> 8) & 0xFF);
            bytes[14] = (byte)(h & 0xFF);
            bytes[15] = (byte)((h >> 8) & 0xFF);
            bytes[16] = 32; // 32 bpp
            bytes[17] = 8;  // 8-bit alpha, bottom-left origin

            int idx = 18;
            for (int i = 0; i < pixels.Length; i++)
            {
                Color32 c = pixels[i];
                bytes[idx++] = c.b; // BGRA order
                bytes[idx++] = c.g;
                bytes[idx++] = c.r;
                bytes[idx++] = c.a;
            }

            return bytes;
        }

        /// <summary>
        /// Decodes a TGA file buffer into a Texture2D.
        /// Supports uncompressed and RLE true-color TGA files.
        /// </summary>
        public static Texture2D LoadTga(byte[] fileBytes)
        {
            if (fileBytes.Length < 18) return null;

            int idLength = fileBytes[0];
            int imageType = fileBytes[2];
            int width = fileBytes[12] | (fileBytes[13] << 8);
            int height = fileBytes[14] | (fileBytes[15] << 8);
            int bpp = fileBytes[16];
            int descriptor = fileBytes[17];
            bool topToBottom = (descriptor & 0x20) != 0;

            if (imageType != 2 && imageType != 10)
                return null; // Only true-color supported

            int bytesPerPixel = bpp / 8;
            if (bytesPerPixel < 3) return null;

            Texture2D tex = new Texture2D(width, height, TextureFormat.RGBA32, false);
            Color32[] colors = new Color32[width * height];
            int offset = 18 + idLength;

            if (imageType == 2) // Uncompressed
            {
                int pixelCount = width * height;
                for (int i = 0; i < pixelCount && offset + bytesPerPixel <= fileBytes.Length; i++)
                {
                    byte b = fileBytes[offset++];
                    byte g = fileBytes[offset++];
                    byte r = fileBytes[offset++];
                    byte a = (bytesPerPixel == 4) ? fileBytes[offset++] : (byte)255;
                    colors[i] = new Color32(r, g, b, a);
                }
            }
            else if (imageType == 10) // RLE
            {
                int pixelCount = width * height;
                int currentPixel = 0;
                while (currentPixel < pixelCount && offset < fileBytes.Length)
                {
                    byte header = fileBytes[offset++];
                    int count = (header & 0x7F) + 1;
                    bool isRle = (header & 0x80) != 0;

                    if (isRle)
                    {
                        byte b = fileBytes[offset++];
                        byte g = fileBytes[offset++];
                        byte r = fileBytes[offset++];
                        byte a = (bytesPerPixel == 4) ? fileBytes[offset++] : (byte)255;
                        var col = new Color32(r, g, b, a);
                        for (int k = 0; k < count && currentPixel < pixelCount; k++)
                        {
                            colors[currentPixel++] = col;
                        }
                    }
                    else
                    {
                        for (int k = 0; k < count && currentPixel < pixelCount && offset + bytesPerPixel <= fileBytes.Length; k++)
                        {
                            byte b = fileBytes[offset++];
                            byte g = fileBytes[offset++];
                            byte r = fileBytes[offset++];
                            byte a = (bytesPerPixel == 4) ? fileBytes[offset++] : (byte)255;
                            colors[currentPixel++] = new Color32(r, g, b, a);
                        }
                    }
                }
            }

            if (topToBottom)
            {
                for (int y = 0; y < height / 2; y++)
                {
                    int topRow = y * width;
                    int botRow = (height - 1 - y) * width;
                    for (int x = 0; x < width; x++)
                    {
                        var tmp = colors[topRow + x];
                        colors[topRow + x] = colors[botRow + x];
                        colors[botRow + x] = tmp;
                    }
                }
            }

            tex.SetPixels32(colors);
            tex.Apply();
            return tex;
        }

        private static Texture2D MakeReadableCopy(Texture2D tex)
        {
            RenderTexture tmp = RenderTexture.GetTemporary(tex.width, tex.height, 0, RenderTextureFormat.ARGB32);
            Graphics.Blit(tex, tmp);
            RenderTexture prev = RenderTexture.active;
            RenderTexture.active = tmp;

            Texture2D readable = new Texture2D(tex.width, tex.height, TextureFormat.RGBA32, false);
            readable.ReadPixels(new Rect(0, 0, tex.width, tex.height), 0, 0);
            readable.Apply();

            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(tmp);
            return readable;
        }

        public static string ResolveDiskPath(string path)
        {
            if (string.IsNullOrEmpty(path)) return "";
            path = path.Replace('\\', '/');

            if (Path.IsPathRooted(path))
                return path;

            return Path.Combine(Directory.GetCurrentDirectory(), path).Replace('\\', '/');
        }

        public static string ResolveAssetPath(string diskPath)
        {
            if (string.IsNullOrEmpty(diskPath)) return "";
            diskPath = diskPath.Replace('\\', '/');

            string projectDir = Directory.GetCurrentDirectory().Replace('\\', '/');
            if (!projectDir.EndsWith("/")) projectDir += "/";

            if (diskPath.StartsWith(projectDir, StringComparison.OrdinalIgnoreCase))
            {
                return diskPath.Substring(projectDir.Length);
            }

            int assetsIdx = diskPath.IndexOf("/Assets/", StringComparison.OrdinalIgnoreCase);
            if (assetsIdx >= 0)
            {
                return diskPath.Substring(assetsIdx + 1);
            }

            if (diskPath.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase) ||
                diskPath.StartsWith("Packages/", StringComparison.OrdinalIgnoreCase))
            {
                return diskPath;
            }

            return diskPath;
        }
    }
}
