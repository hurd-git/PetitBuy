using System;
using System.Drawing;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;

namespace PetitBuy
{
    internal static class Typeface
    {
        private const string ResourceName = "PetitBuy.PetitBuyUI.ttf";
        private const string FamilyName = "PetitBuy UI";
        private static GCHandle _fontBytes;
        private static IntPtr _gdiResource;
        private static PrivateFontCollection _collection;
        private static FontFamily _family;

        [DllImport("gdi32.dll", ExactSpelling = true)]
        private static extern IntPtr AddFontMemResourceEx(IntPtr data, uint size, IntPtr reserved, out uint count);

        [DllImport("gdi32.dll", ExactSpelling = true)]
        private static extern bool RemoveFontMemResourceEx(IntPtr handle);

        // 主程序和测试程序都在创建第一个控件前加载一次，关闭所有窗体后由 finally 释放。
        public static void Load()
        {
            if (_family != null)
            {
                return;
            }

            byte[] data;
            using (var stream = typeof(Typeface).Assembly.GetManifestResourceStream(ResourceName))
            {
                if (stream == null || stream.Length == 0)
                {
                    throw new InvalidDataException("缺少内置字体资源。");
                }

                using (var reader = new BinaryReader(stream))
                {
                    data = reader.ReadBytes(checked((int)stream.Length));
                }
            }

            // 原生 EDIT 通过 GDI 选字，自绘控件使用 GDI+。两者需要分别注册同一份字体。
            // GDI+ 使用期间保持内存地址有效，避免 GC 移动字体数据。
            _fontBytes = GCHandle.Alloc(data, GCHandleType.Pinned);
            IntPtr address = _fontBytes.AddrOfPinnedObject();
            uint count;
            _gdiResource = AddFontMemResourceEx(address, (uint)data.Length, IntPtr.Zero, out count);
            if (_gdiResource == IntPtr.Zero || count == 0)
            {
                throw new InvalidDataException("Windows 无法加载输入框字体。");
            }

            _collection = new PrivateFontCollection();
            _collection.AddMemoryFont(address, data.Length);
            foreach (var family in _collection.Families)
            {
                if (_family == null && family.IsStyleAvailable(FontStyle.Regular) &&
                    family.GetName(1033) == FamilyName)
                {
                    _family = family;
                }
                else
                {
                    family.Dispose();
                }
            }

            if (_family == null)
            {
                throw new InvalidDataException("内置字体的名称或字重不匹配。");
            }
        }

        public static Font Create(float size, GraphicsUnit unit = GraphicsUnit.Point)
        {
            // 未来荧黑 Heavy 的笔画已在字体文件中定型，按 Regular 加载以免 GDI 再次加粗。
            return new Font(_family, size, FontStyle.Regular, unit);
        }

        public static void Release()
        {
            if (_family != null)
            {
                _family.Dispose();
                _family = null;
            }
            if (_collection != null)
            {
                _collection.Dispose();
                _collection = null;
            }
            if (_gdiResource != IntPtr.Zero)
            {
                RemoveFontMemResourceEx(_gdiResource);
                _gdiResource = IntPtr.Zero;
            }
            if (_fontBytes.IsAllocated)
            {
                _fontBytes.Free();
            }
        }
    }
}
