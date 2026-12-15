using System.IO;
using System.Linq;

namespace Server.Utilities
{
    /// <summary>
    /// FORK: R4-341 (r4) -- a name a game sends that the server uses as a file name (a kerbal's, a scenario module's) must be a
    /// plain file name: not empty, no folder separators, no "..", none of the characters a file name may not hold on any
    /// system. Anything else is refused where it arrives, so it never becomes a path.
    /// </summary>
    public static class PlainFileName
    {
        private static readonly char[] NotAllowed = Path.GetInvalidFileNameChars()
            .Concat(new[] { '/', '\\', ':', '*', '?', '"', '<', '>', '|' })
            .Concat(Enumerable.Range(0, 32).Select(c => (char)c))
            .Distinct().ToArray();

        public static bool Is(string name) =>
            !string.IsNullOrWhiteSpace(name) && name.Length <= 200 && name.IndexOfAny(NotAllowed) < 0 &&
            name != "." && !name.Contains("..") && name.Trim() == name && Path.GetFileName(name) == name;
    }
}
//=====================================================================================\
// Fork Change Notes
//-------------------------------------------------------------------------------------/
// 2026-12-15 - R4-341 (r4): new file. Names a game sends are checked before the server uses them as file names.
//-------------------------------------------------------------------------------------/
