using AnimeGamesLauncher.Core;
using System;
using System.IO;
using System.Text;

namespace AnimeGamesLauncher.Linux.Core.Tests
{
    internal static class T
    {
        public static int Passed;
        public static int Failed;

        public static void Section(string title)
        {
            Console.WriteLine();
            Console.WriteLine("== " + title + " ==");
        }

        public static void Run(string name, Action body)
        {
            try
            {
                body();
                Passed++;
                Console.WriteLine("  PASS  " + name);
            }
            catch (Exception ex)
            {
                Failed++;
                Console.WriteLine("  FAIL  " + name + " :: " + ex.Message);
            }
        }

        public static void Eq<TV>(TV expected, TV actual, string what = null)
        {
            if (!object.Equals(expected, actual))
            {
                throw new Exception((what ?? "value") + ": expected [" + expected + "] but got [" + actual + "]");
            }
        }

        public static void True(bool condition, string what = "condition was false")
        {
            if (!condition) throw new Exception(what);
        }

        public static void False(bool condition, string what = "condition was true")
        {
            if (condition) throw new Exception(what);
        }

        public static void Contains(string needle, string haystack, string what = null)
        {
            if (haystack == null || haystack.IndexOf(needle, StringComparison.Ordinal) < 0)
            {
                throw new Exception((what ?? "text") + ": [" + haystack + "] does not contain [" + needle + "]");
            }
        }

        public static TEx Throws<TEx>(Action action, string what) where TEx : Exception
        {
            try
            {
                action();
            }
            catch (TEx ex)
            {
                return ex;
            }
            catch (Exception ex)
            {
                throw new Exception(what + ": expected " + typeof(TEx).Name + " but got " + ex.GetType().Name + ": " + ex.Message);
            }
            throw new Exception(what + ": expected " + typeof(TEx).Name + " but nothing was thrown");
        }
    }

    internal sealed class TempDir : IDisposable
    {
        public string Path { get; private set; }

        public TempDir(string prefix = "agl-linux-test-")
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), prefix + Guid.NewGuid().ToString("N").Substring(0, 10));
            Directory.CreateDirectory(Path);
        }

        public string Sub(params string[] parts)
        {
            string result = Path;
            foreach (string part in parts) result = System.IO.Path.Combine(result, part);
            return result;
        }

        public string Write(string relativePath, string content)
        {
            string full = Sub(relativePath.Replace('/', System.IO.Path.DirectorySeparatorChar));
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(full));
            File.WriteAllText(full, content ?? string.Empty, new UTF8Encoding(false));
            return full;
        }

        public string WriteBytes(string relativePath, int size, byte seed)
        {
            string full = Sub(relativePath.Replace('/', System.IO.Path.DirectorySeparatorChar));
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(full));
            byte[] data = new byte[size];
            for (int i = 0; i < size; i++) data[i] = (byte)(seed + (i * 31));
            File.WriteAllBytes(full, data);
            return full;
        }

        public void Dispose()
        {
            try { LinuxFolderScanner.DeleteDirectorySafe(Path); } catch { }
        }
    }

    internal sealed class SyncProgress : IProgress<MoveProgress>
    {
        public readonly System.Collections.Generic.List<MoveProgress> Reports = new System.Collections.Generic.List<MoveProgress>();
        public Action<MoveProgress> OnReport;

        public void Report(MoveProgress value)
        {
            lock (Reports) Reports.Add(value);
            if (OnReport != null) OnReport(value);
        }
    }
}
