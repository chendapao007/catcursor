using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Windows.Forms;

namespace CatCursorLite
{
    // Register the resolver before JIT-compiling any code that uses SkiaSharp.
    static class SingleFile
    {
        static readonly Assembly App=typeof(SingleFile).Assembly;
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        static extern IntPtr LoadLibraryEx(string path,IntPtr reserved,uint flags);

        static Assembly Resolve(object sender,ResolveEventArgs args)
        {
            string name=new AssemblyName(args.Name).Name;
            using(var stream=App.GetManifestResourceStream("managed."+name+".dll")) {
                if(stream==null) return null;
                using(var reader=new BinaryReader(stream))
                    return Assembly.Load(reader.ReadBytes(checked((int)stream.Length)));
            }
        }

        static string Digest(Stream stream)
        {
            using(var hash=SHA256.Create()) return BitConverter.ToString(hash.ComputeHash(stream)).Replace("-","");
        }

        static void PrepareNative()
        {
            const string dll="libSkiaSharp.dll";
            string local=Environment.GetEnvironmentVariable("LOCALAPPDATA");
            if(string.IsNullOrEmpty(local)) local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            using(var source=App.GetManifestResourceStream(dll)) {
                string digest=Digest(source);
                string dir=Path.Combine(local,"CatNative","runtime",digest.Substring(0,16));
                Directory.CreateDirectory(dir);
                string path=Path.Combine(dir,dll);
                if(!File.Exists(path)) {
                    // Concurrent first launches must not observe a partial DLL.
                    string temp=Path.Combine(dir,Path.GetRandomFileName());
                    try {
                        source.Position=0;
                        using(var target=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                            source.CopyTo(target);
                        try { File.Move(temp,path); }
                        catch(IOException) { if(!File.Exists(path)) throw; }
                    } finally { if(File.Exists(temp)) File.Delete(temp); }
                }
                using(var cached=File.OpenRead(path)) {
                    if(Digest(cached)!=digest) throw new InvalidDataException("图形库校验失败，请删除缓存文件后重试。\n"+path);
                    // Resolve native dependencies only from its directory and System32.
                    if(LoadLibraryEx(path,IntPtr.Zero,0x100|0x800)==IntPtr.Zero)
                        throw new System.ComponentModel.Win32Exception();
                }
                foreach(string name in new[]{"LICENSE.txt","DOTNET-LICENSE.txt","THIRD-PARTY-NOTICES.txt","使用说明.txt"}) {
                    string note=Path.Combine(dir,name);
                    if(File.Exists(note)) continue;
                    try {
                        using(var input=App.GetManifestResourceStream(name))
                        using(var output=new FileStream(note,FileMode.CreateNew,FileAccess.Write))
                            input.CopyTo(output);
                    } catch(IOException) { if(!File.Exists(note)) throw; }
                }
            }
        }

        [STAThread]
        static int Main(string[] args)
        {
            try {
                AppDomain.CurrentDomain.AssemblyResolve+=Resolve;
                PrepareNative();
                return Prototype.Main(args);
            } catch(Exception error) {
                if(args.Length==2) File.WriteAllText(args[1]+".error.txt",error.ToString());
                else MessageBox.Show(error.Message,"CatNative");
                return 1;
            }
        }
    }
}
