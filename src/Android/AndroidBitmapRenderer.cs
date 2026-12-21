using Android.Views;
using Android.Widget;
using AwAUI;
using AwAUI.Android;
using AwAUI.Graphics;
using AwAUI.Render;
using Bitmap = Android.Graphics.Bitmap;
using PixelFormat = AwAUI.Graphics.PixelFormat;

namespace Relay;

// Android's emulator can stall indefinitely inside ANativeWindow_lock when
// presenting software frames. Rasterize directly into a reusable Android bitmap
// and let the view compositor present it, keeping buffer dequeue off the UI thread.
internal sealed class AndroidBitmapRenderer(AndroidPlatform platform) : RenderBackend
{
    readonly SoftwareRenderBackend raster = new();
    BitmapSurface? display;

    public override string Name => raster.Name;
    public override BackendCapabilities Capabilities => raster.Capabilities;
    public override RenderTarget CreateOffscreenTarget(PixelSize size, double scale) =>
        raster.CreateOffscreenTarget(size, scale);

    public override RenderTarget CreateRenderTarget(NativeSurface surface)
    {
        display ??= new BitmapSurface(platform.CurrentWindow!, surface);
        return raster.CreateRenderTarget(display);
    }

    public override void Dispose()
    {
        display?.Release();
        display = null;
        raster.Dispose();
    }

    sealed class BitmapSurface : NativeSurface, IFramebufferSurface, ILockedFramebuffer
    {
        readonly NativeSurface source;
        readonly ImageView view;
        Bitmap? bitmap;

        public BitmapSurface(AndroidWindow window, NativeSurface source)
        {
            this.source = source;
            // The original SurfaceView continues to own input, focus, IME and
            // frame scheduling. Keep the native control overlay above the image.
            view = new ImageView(window.Activity) { ImportantForAccessibility = ImportantForAccessibility.No };
            view.SetScaleType(ImageView.ScaleType.FitXy);
            window.RootContainer.AddView(view, 1, new FrameLayout.LayoutParams(
                ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));
        }

        public override PixelSize Size => source.Size.IsEmpty ? new PixelSize(1, 1) : source.Size;
        public override double Scale => source.Scale;
        public IntPtr Address { get; private set; }
        public int RowBytes => bitmap!.RowBytes;
        public PixelFormat Format => PixelFormat.Rgba8888;

        public ILockedFramebuffer Lock()
        {
            var size = Size;
            if (bitmap == null || bitmap.Width != size.Width || bitmap.Height != size.Height)
            {
                var old = bitmap;
                bitmap = Bitmap.CreateBitmap(size.Width, size.Height, Bitmap.Config.Argb8888!);
                view.SetImageBitmap(bitmap);
                old?.Dispose();
            }
            Address = bitmap.LockPixels();
            return this;
        }

        void IDisposable.Dispose()
        {
            bitmap!.UnlockPixels();
            Address = IntPtr.Zero;
            view.Invalidate();
        }

        public void Release()
        {
            view.SetImageDrawable(null);
            view.Dispose();
            bitmap?.Dispose();
        }
    }
}
