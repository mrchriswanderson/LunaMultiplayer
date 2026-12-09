using LmpCommon;
using LmpCommon.Enums;
using LmpGlobal;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Web;
using System.Web.UI;
using uhttpsharp;
using HttpResponse = uhttpsharp.HttpResponse;

namespace LmpMasterServer.Http.Handlers
{
    public class ServerListHandler : IHttpRequestHandler
    {
        private static readonly KeyValuePair<string, string> cspHeader = new("Content-Security-Policy", "default-src 'self' 'unsafe-eval'; img-src 'self' data:");
        private static readonly List<KeyValuePair<string, string>> headerList =  new() {cspHeader};

        public async Task Handle(IHttpContext context, Func<Task> next)
        {
            context.Response = new HttpResponse(HttpResponseCode.Ok, await GetServerListAsync(), headerList, false);
        }

        private static Task<string> GetServerListAsync()
        {
            return Task.Run(() =>
            {
                var servers = Lidgren.MasterServer.ServerDictionary.Values.Select(s => (ServerInfo)s).ToArray();

                using (var stringWriter = new StringWriter())
                using (var writer = new HtmlTextWriter(stringWriter))
                {
                    writer.Write("<!DOCTYPE html>");
                    writer.RenderBeginTag(HtmlTextWriterTag.Html);
                    RenderMetadata(writer);
                    writer.RenderBeginTag(HtmlTextWriterTag.Body);

                    RenderHeader(writer, servers);

                    RenderServersTable(writer, servers);
                    RenderFooter(writer);
                    writer.RenderEndTag();
                    writer.RenderEndTag();

                    return stringWriter.ToString();
                }
            });
        }

        private static void RenderMetadata(HtmlTextWriter writer)
        {
            // HtmlTextWriter makes <script> tags self-closing, which violates the HTML standard and is rejected by browsers.
            // So let's just do the <head> manually.
            writer.Write(@"
<head>
	<title>Luna Multiplayer servers</title>
	<link rel=""stylesheet"" type=""text/css"" href=""css/style.css"" />
	<link rel=""stylesheet"" type=""text/css"" href=""css/jquery.tablesorter-theme-2.31.3.default.min.css"" />
	<script src=""js/jquery-3.6.3.min.js""></script>
	<script src=""js/jquery.metadata.js""></script>
	<script src=""js/jquery.tablesorter-2.31.3.min.js""></script>
	<script src=""js/lmp.js""></script>
</head>
");
        }

        private static void RenderHeader(HtmlTextWriter writer, ServerInfo[] servers)
        {

            writer.RenderBeginTag(HtmlTextWriterTag.H1); writer.Write($"Luna Multiplayer servers - Version {ForkInfo.Version}"); // FORK: lmp-cs19 (2) writer.RenderEndTag();

            writer.RenderBeginTag(HtmlTextWriterTag.H3);
            writer.Write($"Servers: {servers.Length}");
            writer.WriteBreak();
            writer.Write($"Players: {servers.Sum(s => s.PlayerCount)}");
            writer.RenderEndTag();
            
        }

        private static void RenderFooter(HtmlTextWriter writer)
        {
            writer.RenderBeginTag(HtmlTextWriterTag.P);
            writer.RenderBeginTag(HtmlTextWriterTag.Small);

            writer.AddAttribute(HtmlTextWriterAttribute.Href, RepoConstants.OfficialWebsite);
            writer.RenderBeginTag(HtmlTextWriterTag.A);
            writer.Write("Luna Multiplayer");
            writer.RenderEndTag();

            writer.Write(" - ");

            writer.AddAttribute(HtmlTextWriterAttribute.Href, RepoConstants.RepoUrl);
            writer.RenderBeginTag(HtmlTextWriterTag.A);
            writer.Write("GitHub Repository");
            writer.RenderEndTag();

            writer.RenderEndTag();
            writer.RenderEndTag();
        }

        private static void RenderServersTable(HtmlTextWriter writer, ServerInfo[] servers)
        {
            writer.AddAttribute(HtmlTextWriterAttribute.Id, "LmpTable");
            writer.AddAttribute(HtmlTextWriterAttribute.Class, "tablesorter");
            writer.RenderBeginTag(HtmlTextWriterTag.Table);

            writer.RenderBeginTag("thead");
            writer.RenderBeginTag(HtmlTextWriterTag.Tr);
            writer.RenderBeginTag(HtmlTextWriterTag.Th); writer.Write("IPv4 Address"); writer.RenderEndTag();
            writer.RenderBeginTag(HtmlTextWriterTag.Th); writer.Write("IPv6 Address"); writer.RenderEndTag();
            writer.RenderBeginTag(HtmlTextWriterTag.Th); writer.Write("Country"); writer.RenderEndTag();
            writer.RenderBeginTag(HtmlTextWriterTag.Th); writer.Write("Password"); writer.RenderEndTag();
            writer.RenderBeginTag(HtmlTextWriterTag.Th); writer.Write("Name"); writer.RenderEndTag();
            writer.RenderBeginTag(HtmlTextWriterTag.Th); writer.Write("Version"); writer.RenderEndTag(); // FORK: R4-27 (r4)
            writer.RenderBeginTag(HtmlTextWriterTag.Th); writer.Write("Description"); writer.RenderEndTag();
            writer.RenderBeginTag(HtmlTextWriterTag.Th); writer.Write("URL"); writer.RenderEndTag();
            writer.RenderBeginTag(HtmlTextWriterTag.Th); writer.Write("Game mode"); writer.RenderEndTag();
            writer.RenderBeginTag(HtmlTextWriterTag.Th); writer.Write("Players"); writer.RenderEndTag();
            writer.RenderBeginTag(HtmlTextWriterTag.Th); writer.Write("Max players"); writer.RenderEndTag();
            writer.RenderBeginTag(HtmlTextWriterTag.Th); writer.Write("Dedicated"); writer.RenderEndTag();
            writer.RenderBeginTag(HtmlTextWriterTag.Th); writer.Write("Mod control"); writer.RenderEndTag();
            writer.RenderBeginTag(HtmlTextWriterTag.Th); writer.Write("Terrain quality"); writer.RenderEndTag();
            writer.RenderBeginTag(HtmlTextWriterTag.Th); writer.Write("Cheats"); writer.RenderEndTag();
            writer.RenderEndTag();
            writer.RenderEndTag();

            writer.RenderBeginTag("tbody");
            foreach (var server in servers)
            {
                try
                {
                    writer.RenderBeginTag(HtmlTextWriterTag.Tr);
                    writer.RenderBeginTag(HtmlTextWriterTag.Td); writer.Write(HttpUtility.HtmlEncode(server.ExternalEndpoint)); writer.RenderEndTag();
                    writer.RenderBeginTag(HtmlTextWriterTag.Td); writer.Write(HttpUtility.HtmlEncode(server.InternalEndpoint6)); writer.RenderEndTag();
                    writer.RenderBeginTag(HtmlTextWriterTag.Td); writer.Write(HttpUtility.HtmlEncode(server.Country)); writer.RenderEndTag();
                    writer.RenderBeginTag(HtmlTextWriterTag.Td); writer.Write(HttpUtility.HtmlEncode(server.Password)); writer.RenderEndTag();
                    writer.RenderBeginTag(HtmlTextWriterTag.Td); writer.Write(HttpUtility.HtmlEncode(server.ServerName)); writer.RenderEndTag();
                    // FORK: R4-27 (r4) -- each server's fork version, or upstream's number from a server that does not send one
                    writer.RenderBeginTag(HtmlTextWriterTag.Td); writer.Write(HttpUtility.HtmlEncode(string.IsNullOrEmpty(server.ForkVersion) ? server.ServerVersion : server.ForkVersion)); writer.RenderEndTag();
                    writer.RenderBeginTag(HtmlTextWriterTag.Td); writer.Write(HttpUtility.HtmlEncode(server.Description)); writer.RenderEndTag();
                    writer.RenderBeginTag(HtmlTextWriterTag.Td);
                    if (!string.IsNullOrEmpty(server.Website))
                    {
                        writer.AddAttribute(HtmlTextWriterAttribute.Href, server.Website);
                        writer.RenderBeginTag(HtmlTextWriterTag.A); writer.Write(HttpUtility.HtmlEncode(server.WebsiteText)); writer.RenderEndTag();
                    }
                    writer.RenderEndTag();
                    writer.RenderBeginTag(HtmlTextWriterTag.Td); writer.Write(HttpUtility.HtmlEncode((GameMode)server.GameMode)); writer.RenderEndTag();
                    writer.RenderBeginTag(HtmlTextWriterTag.Td); writer.Write(HttpUtility.HtmlEncode(server.PlayerCount)); writer.RenderEndTag();
                    writer.RenderBeginTag(HtmlTextWriterTag.Td); writer.Write(HttpUtility.HtmlEncode(server.MaxPlayers)); writer.RenderEndTag();
                    writer.RenderBeginTag(HtmlTextWriterTag.Td); writer.Write(HttpUtility.HtmlEncode(server.DedicatedServer)); writer.RenderEndTag();
                    writer.RenderBeginTag(HtmlTextWriterTag.Td); writer.Write(HttpUtility.HtmlEncode(server.ModControl)); writer.RenderEndTag();
                    writer.RenderBeginTag(HtmlTextWriterTag.Td); writer.Write(HttpUtility.HtmlEncode((TerrainQuality)server.TerrainQuality)); writer.RenderEndTag();
                    writer.RenderBeginTag(HtmlTextWriterTag.Td); writer.Write(HttpUtility.HtmlEncode(server.Cheats)); writer.RenderEndTag();
                    writer.RenderEndTag();
                }
                catch (Exception)
                {
                    // ignored
                }
            }
            writer.RenderEndTag();

            writer.RenderEndTag();
        }
    }

}
//=====================================================================================\
// Fork Change Notes (oldest first; add new entries at the end)
//   Fork: mrchriswanderson/LunaMultiplayer, from LunaMultiplayer/LunaMultiplayer
//   master 8550d29a. Each change is marked in the code with a "FORK: lmp-csNN (n)"
//   comment; what it does, why, and how it was tested are here. Each change set's
//   full write-up is in CustomCodeDoc/change-sets/lmp-csNN-<slug>.md.
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-06 - lmp-cs19: the fork's releases (r1, r2 ...).
//   Write-up: CustomCodeDoc/change-sets/lmp-cs19-fork-releases.md
//   The release shown as "0.30.0r1" (ForkInfo.Version) where people read the version:
//   the status window, the start lines, the console titles, the master server's page
//   (Chris: "making sure all of the releases for this fork (as R1) are seen clearly").
//   Upstream's 0.30.0 stays the version games and servers compare.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
