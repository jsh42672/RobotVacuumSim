using UnityEngine;

public static class SegFormerPrePost
{
    public const int ModelSize = 512;
    public const float DefaultThreshold = 0.55f;

    private static readonly float[] Mean = { 0.485f, 0.456f, 0.406f };
    private static readonly float[] Std = { 0.229f, 0.224f, 0.225f };

    public struct PreprocessInfo
    {
        public int OriginalWidth;
        public int OriginalHeight;
        public int ContentLeft;
        public int ContentTop;
        public int ContentWidth;
        public int ContentHeight;
    }

    // Returns normalized NCHW RGB data with shape [1, 3, 512, 512].
    public static float[] Preprocess(Texture2D source, out PreprocessInfo info)
    {
        int originalWidth = source.width;
        int originalHeight = source.height;
        float scale = Mathf.Min(
            (float)ModelSize / originalWidth,
            (float)ModelSize / originalHeight
        );
        int contentWidth = Mathf.Max(1, Mathf.RoundToInt(originalWidth * scale));
        int contentHeight = Mathf.Max(1, Mathf.RoundToInt(originalHeight * scale));
        int contentLeft = (ModelSize - contentWidth) / 2;
        int contentTop = (ModelSize - contentHeight) / 2;
        int plane = ModelSize * ModelSize;

        var input = new float[3 * plane];
        for (int i = 0; i < plane; i++)
        {
            input[i] = -Mean[0] / Std[0];
            input[plane + i] = -Mean[1] / Std[1];
            input[2 * plane + i] = -Mean[2] / Std[2];
        }

        for (int y = 0; y < contentHeight; y++)
        {
            float srcY = ((y + 0.5f) / contentHeight) * originalHeight - 0.5f;

            for (int x = 0; x < contentWidth; x++)
            {
                float srcX = ((x + 0.5f) / contentWidth) * originalWidth - 0.5f;
                Color c = SampleTopLeftBilinear(source, srcX, srcY);
                int dstX = contentLeft + x;
                int dstY = contentTop + y;
                int index = dstY * ModelSize + dstX;

                input[index] = (c.r - Mean[0]) / Std[0];
                input[plane + index] = (c.g - Mean[1]) / Std[1];
                input[2 * plane + index] = (c.b - Mean[2]) / Std[2];
            }
        }

        info = new PreprocessInfo
        {
            OriginalWidth = originalWidth,
            OriginalHeight = originalHeight,
            ContentLeft = contentLeft,
            ContentTop = contentTop,
            ContentWidth = contentWidth,
            ContentHeight = contentHeight
        };

        return input;
    }

    // The exported ONNX output is [1, 1, 512, 512] liquid probability.
    public static Texture2D Postprocess(
        float[] liquidProbability,
        PreprocessInfo info,
        float threshold = DefaultThreshold
    )
    {
        var mask = new Texture2D(
            info.OriginalWidth,
            info.OriginalHeight,
            TextureFormat.R8,
            false
        );

        for (int y = 0; y < info.OriginalHeight; y++)
        {
            int modelY = info.ContentTop + Mathf.Clamp(
                Mathf.RoundToInt(
                    ((y + 0.5f) / info.OriginalHeight) * info.ContentHeight - 0.5f
                ),
                0,
                info.ContentHeight - 1
            );

            for (int x = 0; x < info.OriginalWidth; x++)
            {
                int modelX = info.ContentLeft + Mathf.Clamp(
                    Mathf.RoundToInt(
                        ((x + 0.5f) / info.OriginalWidth) * info.ContentWidth - 0.5f
                    ),
                    0,
                    info.ContentWidth - 1
                );
                int index = modelY * ModelSize + modelX;
                byte value = liquidProbability[index] >= threshold
                    ? (byte)255
                    : (byte)0;
                mask.SetPixel(
                    x,
                    info.OriginalHeight - 1 - y,
                    new Color32(value, value, value, 255)
                );
            }
        }

        mask.Apply(false);
        return mask;
    }

    private static Color SampleTopLeftBilinear(
        Texture2D source,
        float x,
        float yTopDown
    )
    {
        x = Mathf.Clamp(x, 0, source.width - 1);
        yTopDown = Mathf.Clamp(yTopDown, 0, source.height - 1);

        int x0 = Mathf.FloorToInt(x);
        int y0 = Mathf.FloorToInt(yTopDown);
        int x1 = Mathf.Min(x0 + 1, source.width - 1);
        int y1 = Mathf.Min(y0 + 1, source.height - 1);
        float tx = x - x0;
        float ty = yTopDown - y0;

        Color top = Color.Lerp(
            GetPixelTopLeft(source, x0, y0),
            GetPixelTopLeft(source, x1, y0),
            tx
        );
        Color bottom = Color.Lerp(
            GetPixelTopLeft(source, x0, y1),
            GetPixelTopLeft(source, x1, y1),
            tx
        );
        return Color.Lerp(top, bottom, ty);
    }

    private static Color GetPixelTopLeft(Texture2D source, int x, int yTopDown)
    {
        return source.GetPixel(x, source.height - 1 - yTopDown);
    }
}
