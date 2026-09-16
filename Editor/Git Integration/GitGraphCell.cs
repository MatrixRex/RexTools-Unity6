using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace RexTools.GitIntegration.Editor
{
    /// <summary>
    /// GPU-accelerated vector graph cell for Git commit history rows using Painter2D.
    /// Replaces raw ASCII glyphs (*, |, /, \) with multi-colored branches and circular commit nodes.
    /// </summary>
    public class GitGraphCell : VisualElement
    {
        private readonly string graphPattern;
        private readonly bool isCommitRow;

        public static readonly Color[] LaneColors = new[]
        {
            new Color(0.24f, 0.60f, 1.00f), // #3D99FF - Vibrant Blue (Main)
            new Color(0.18f, 0.80f, 0.44f), // #2ECC71 - Emerald Green
            new Color(0.68f, 0.42f, 0.96f), // #AE6BFF - Purple
            new Color(1.00f, 0.65f, 0.15f), // #FFA626 - Amber / Orange
            new Color(0.96f, 0.32f, 0.48f), // #F5527A - Pink / Rose
            new Color(0.12f, 0.78f, 0.82f), // #1FC7D1 - Teal / Cyan
            new Color(0.95f, 0.75f, 0.10f), // #F1C40F - Sun Gold
        };

        private static readonly Color DarkCenterColor = new Color(0.14f, 0.14f, 0.14f);

        public GitGraphCell(string pattern, bool isCommit = true, float cellWidth = 90f)
        {
            graphPattern = pattern ?? string.Empty;
            isCommitRow = isCommit;

            AddToClassList("git-history-graph-cell");

            SetCellWidth(cellWidth);
            style.alignSelf = Align.Stretch;

            generateVisualContent += OnGenerateVisualContent;
        }

        public void SetCellWidth(float width)
        {
            style.width = width;
            style.minWidth = width;
        }

        private void OnGenerateVisualContent(MeshGenerationContext mgc)
        {
            if (string.IsNullOrEmpty(graphPattern)) return;

            var painter = mgc.painter2D;
            float h = contentRect.height > 0 ? contentRect.height : 24f;
            float midY = h * 0.5f;
            float colStep = 9f;
            float startX = 12f;

            float GetX(int col) => startX + col * colStep;

            Color GetColor(int col)
            {
                int lane = col / 2;
                return LaneColors[Mathf.Abs(lane) % LaneColors.Length];
            }

            int len = graphPattern.Length;

            // Pass 1: Draw track lines (verticals, merges, branches)
            for (int i = 0; i < len; i++)
            {
                char c = graphPattern[i];
                float x = GetX(i);
                Color color = GetColor(i);

                if (c == '|')
                {
                    DrawLine(painter, new Vector2(x, 0), new Vector2(x, h), color, 2f);
                }
                else if (c == '*')
                {
                    // Vertical line behind commit node
                    DrawLine(painter, new Vector2(x, 0), new Vector2(x, h), color, 2f);
                }
                else if (c == '/')
                {
                    if (i % 2 != 0)
                    {
                        // Odd column (e.g. 1, 3, 5): diagonal merge from lane (i+1)/2 into lane (i-1)/2
                        float topX = GetX(i + 1);
                        float botX = GetX(i - 1);
                        Color mergeColor = GetColor(i + 1);
                        DrawLine(painter, new Vector2(topX, 0), new Vector2(botX, h), mergeColor, 2f);
                    }
                    else
                    {
                        // Even column: lane pass-through in current column
                        DrawLine(painter, new Vector2(x, 0), new Vector2(x, h), color, 2f);
                    }
                }
                else if (c == '\\')
                {
                    if (i % 2 != 0)
                    {
                        // Odd column (e.g. 1, 3, 5): diagonal branch from lane (i-1)/2 into lane (i+1)/2
                        float topX = GetX(i - 1);
                        float botX = GetX(i + 1);
                        Color branchColor = GetColor(i + 1);
                        DrawLine(painter, new Vector2(topX, 0), new Vector2(botX, h), branchColor, 2f);
                    }
                    else
                    {
                        // Even column: lane pass-through in current column
                        DrawLine(painter, new Vector2(x, 0), new Vector2(x, h), color, 2f);
                    }
                }
                else if (c == '_')
                {
                    // Horizontal connector line along the bottom
                    float leftX = GetX(i - 1);
                    float rightX = GetX(i + 1);
                    Color horizColor = (i + 1 < len) ? GetColor(i + 1) : color;
                    DrawLine(painter, new Vector2(leftX, h), new Vector2(rightX, h), horizColor, 2f);
                }
            }

            // Pass 2: Draw commit nodes (drawn on top of lines)
            for (int i = 0; i < len; i++)
            {
                if (graphPattern[i] == '*')
                {
                    float x = GetX(i);
                    Color color = GetColor(i);
                    Vector2 center = new Vector2(x, midY);

                    // Outer node circle
                    DrawCircle(painter, center, 4.5f, color);

                    // Inner dark core
                    DrawCircle(painter, center, 2.0f, DarkCenterColor);
                }
            }
        }

        private static void DrawLine(Painter2D painter, Vector2 start, Vector2 end, Color color, float width)
        {
            painter.strokeColor = color;
            painter.lineWidth = width;
            painter.BeginPath();
            painter.MoveTo(start);
            painter.LineTo(end);
            painter.Stroke();
        }

        private static void DrawCircle(Painter2D painter, Vector2 center, float radius, Color color)
        {
            painter.BeginPath();
            const int segments = 16;
            for (int i = 0; i <= segments; i++)
            {
                float angle = i * (Mathf.PI * 2f / segments);
                float px = center.x + Mathf.Cos(angle) * radius;
                float py = center.y + Mathf.Sin(angle) * radius;
                if (i == 0) painter.MoveTo(new Vector2(px, py));
                else painter.LineTo(new Vector2(px, py));
            }
            painter.ClosePath();
            painter.fillColor = color;
            painter.Fill();
        }
    }
}
