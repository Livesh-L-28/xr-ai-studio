using System;
using UnityEngine;

namespace XRAI.Toolkit.Components
{
    /// <summary>Captures a bounded Unity camera frame for a configured vision provider.</summary>
    public static class UnityCameraVisionCapture
    {
        public static byte[] CapturePng(Camera camera, int width = 640, int height = 480)
        {
            if (camera == null) throw new ArgumentNullException(nameof(camera));
            width = Mathf.Clamp(width, 64, 1920);
            height = Mathf.Clamp(height, 64, 1080);
            RenderTexture target = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32);
            RenderTexture previousTarget = camera.targetTexture;
            RenderTexture previousActive = RenderTexture.active;
            Texture2D image = null;
            try
            {
                camera.targetTexture = target;
                camera.Render();
                RenderTexture.active = target;
                image = new Texture2D(width, height, TextureFormat.RGB24, false);
                image.ReadPixels(new Rect(0, 0, width, height), 0, 0, false);
                image.Apply(false, false);
                byte[] png = image.EncodeToPNG();
                if (png == null || png.Length == 0 || png.Length > 20 * 1024 * 1024)
                    throw new InvalidOperationException("Camera capture produced an empty or oversized PNG frame.");
                return png;
            }
            finally
            {
                RenderTexture.active = previousActive;
                camera.targetTexture = previousTarget;
                RenderTexture.ReleaseTemporary(target);
                if (image != null)
                {
                    if (Application.isPlaying) UnityEngine.Object.Destroy(image);
                    else UnityEngine.Object.DestroyImmediate(image);
                }
            }
        }
    }
}
