using System;
using UnityEditor;
using UnityEngine;

namespace RexTools.ImageResizer.Editor
{
    public enum ResizerItemStatus
    {
        Pending,
        Oversized,
        Optimal,
        Resizing,
        Success,
        Failed,
        Skipped
    }

    /// <summary>
    /// Model representing an image asset analyzed by the Image Resizer system.
    /// </summary>
    [Serializable]
    public class ImageResizerItem
    {
        public string AssetPath { get; set; }
        public string FullDiskPath { get; set; }
        public string FileName { get; set; }
        public string Extension { get; set; }
        public long FileSizeBytes { get; set; }
        public int SourceWidth { get; set; }
        public int SourceHeight { get; set; }
        public int MaxImportSize { get; set; }
        public int TargetWidth { get; set; }
        public int TargetHeight { get; set; }
        public bool IsOversized { get; set; }
        public bool IsSelected { get; set; }
        public ResizerItemStatus Status { get; set; }
        public string StatusMessage { get; set; }
        public long NewFileSizeBytes { get; set; }

        public string SourceDimensionsText => $"{SourceWidth} × {SourceHeight}";
        public string TargetDimensionsText => IsOversized ? $"{TargetWidth} × {TargetHeight}" : $"{SourceWidth} × {SourceHeight}";
        public string FormattedOriginalSize => EditorUtility.FormatBytes(FileSizeBytes);
        public string FormattedNewSize => NewFileSizeBytes > 0 ? EditorUtility.FormatBytes(NewFileSizeBytes) : "-";

        /// <summary>
        /// Rough estimate of disk bytes that will be freed by resizing the master image file.
        /// </summary>
        public long EstimatedSavingsBytes
        {
            get
            {
                if (!IsOversized || FileSizeBytes <= 0 || SourceWidth <= 0 || SourceHeight <= 0)
                    return 0;

                double srcPixels = (double)SourceWidth * SourceHeight;
                double tgtPixels = (double)TargetWidth * TargetHeight;
                double ratio = tgtPixels / srcPixels;
                return (long)(FileSizeBytes * Math.Max(0.0, 1.0 - ratio));
            }
        }
    }
}
