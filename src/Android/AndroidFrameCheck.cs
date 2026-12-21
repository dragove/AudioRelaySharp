using Android.Graphics;
using Android.Views;
using AwAUI.UI;

namespace Relay;

// Some Android drivers acknowledge every Vulkan present but display only a
// solid white or black surface. Check our own first populated frame once,
// repeating only a blank result. No screen capture permission or storage.
internal sealed class AndroidFrameCheck(UIHost host, SurfaceView view, VulkanFirstRenderer renderer)
    : Java.Lang.Object, PixelCopy.IOnPixelCopyFinishedListener
{
    const int Side = 8;
    readonly Bitmap sample = Bitmap.CreateBitmap(Side, Side, Bitmap.Config.Argb8888!);
    bool confirming, retriedEmptyQueue;

    public static void Attach(UIHost host, SurfaceView view, VulkanFirstRenderer renderer)
    {
        host.FrameCompleted += Check;
        void Check(UIHost ui)
        {
            if (!ui.LastFrame.Rendered || ui.PresentedFrame.IsEmpty) return;
            ui.FrameCompleted -= Check;
            if (renderer.UsingVulkan) new AndroidFrameCheck(ui, view, renderer).Read();
        }
    }

    void Read()
    {
        if (renderer.UsingVulkan && view.IsAttachedToWindow && view.Holder?.Surface?.IsValid == true &&
            view.Handler is { } handler)
        {
            try
            {
                PixelCopy.Request(view, sample, this, handler);
                return;
            }
            catch (Java.Lang.IllegalArgumentException) { } // The surface was detached.
        }
        Finish();
    }

    public void OnPixelCopyFinished(int result)
    {
        if (!renderer.UsingVulkan || !view.IsAttachedToWindow)
        {
            Finish();
            return;
        }
        if (result == (int)PixelCopyResult.ErrorSourceNoData && !retriedEmptyQueue)
        {
            // The compositor has not dequeued the first buffer yet. A failed
            // read is never evidence of a black or white frame.
            retriedEmptyQueue = true;
            if (view.PostDelayed(Read, 100)) return;
        }
        else if (result == (int)PixelCopyResult.Success)
        {
            int[] pixels = new int[Side * Side];
            sample.GetPixels(pixels, 0, Side, 0, 0, Side, Side);
            if (VulkanFirstRenderer.IsBlankFrame(pixels))
            {
                if (confirming)
                {
                    renderer.RejectBlankSurface();
                    host.Root.RootElement.MarkDirty(ElementDirtyFlags.Paint);
                    host.RequestFrame();
                }
                else
                {
                    confirming = true;
                    if (view.PostDelayed(Read, 160)) return;
                }
            }
        }
        Finish();
    }

    void Finish()
    {
        sample.Dispose();
        Dispose();
    }
}
