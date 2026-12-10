using System.Runtime.InteropServices;

namespace Teuria.OnlineCoOp;

public static class Clipboard
{
    private const string Sdl = "SDL2";
    private static bool unavailable;

    public static string? Get()
    {
        if (unavailable)
        {
            return null;
        }

        try
        {
            var text = SDL_GetClipboardText();
            if (text == IntPtr.Zero)
            {
                return null;
            }

            try
            {
                return Marshal.PtrToStringUTF8(text);
            }
            finally
            {
                SDL_free(text);
            }
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
        {
            unavailable = true;
            return null;
        }
    }

    public static bool Set(string text)
    {
        if (unavailable)
        {
            return false;
        }

        try
        {
            return SDL_SetClipboardText(text) == 0;
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
        {
            unavailable = true;
            return false;
        }
    }

    [DllImport(Sdl, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr SDL_GetClipboardText();

    [DllImport(Sdl, CallingConvention = CallingConvention.Cdecl)]
    private static extern int SDL_SetClipboardText([MarshalAs(UnmanagedType.LPUTF8Str)] string text);

    [DllImport(Sdl, CallingConvention = CallingConvention.Cdecl)]
    private static extern void SDL_free(IntPtr memory);
}
