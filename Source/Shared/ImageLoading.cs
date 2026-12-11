using System;
using UnityEngine;

namespace PraetorisClient
{
    internal static class ImageLoading
    {
        // Unity 6 also exposes a Span overload unavailable to this net481 plugin.
        internal static readonly Func<Texture2D, byte[], bool, bool> LoadImage =
            (Func<Texture2D, byte[], bool, bool>)Delegate.CreateDelegate(typeof(Func<Texture2D, byte[], bool, bool>),
                typeof(ImageConversion).GetMethod("LoadImage", new[] { typeof(Texture2D), typeof(byte[]), typeof(bool) }));
    }
}
