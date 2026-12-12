using System;
using System.Diagnostics;
using System.IO;
using System.Net.Security;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using System.Xml;
using System.Xml.Linq;

namespace Phantom;

internal class ProxiedConnection
{
    private MainController MainController { get; set; }

    private SslStream Incoming { get; set; } = null!;
    private SslStream Outgoing { get; set; } = null!;
    private bool Connected { get; set; } = true;
    private string LastPresence { get; set; } = null!; // we resend this if the state changes
    private bool InsertedFakePlayer { get; set; } = false;
    private bool SentFakePlayerPresence { get; set; } = false;
    private string? ValorantVersion { get; set; } = null;

    internal event EventHandler? ConnectionErrored;

    internal ProxiedConnection(MainController main, SslStream incoming, SslStream outgoing)
    {
        MainController = main;
        Incoming = incoming;
        Outgoing = outgoing;
    }

    public void Start()
    {
        Task.Run(IncomingLoopAsync);
        Task.Run(OutgoingLoopAsync);
    }

    private async Task IncomingLoopAsync()
    {
        try
        {
            int byteCount;
            var bytes = new byte[8192 * 2];

            do
            {
                byteCount = await Incoming.ReadAsync(bytes, 0, bytes.Length);
                if (byteCount == 0)
                    break;

                // Fast path: only decode to a string when the packet might be a
                // presence stanza or a message involving our fake player. For the
                // vast majority of packets we just forward the raw bytes, which
                // avoids expensive UTF-8 decoding and XML parsing on the hot path.
                var needsInspection = MightContain(bytes, byteCount, PresenceMarker)
                                      || MightContain(bytes, byteCount, FakePlayerMarker);

                if (!needsInspection)
                {
                    await Outgoing.WriteAsync(bytes, 0, byteCount);
                    if (InsertedFakePlayer && !SentFakePlayerPresence)
                        await SendFakePlayerPresenceAsync();
                    continue;
                }

                var content = Encoding.UTF8.GetString(bytes, 0, byteCount);

                // If this is possibly a presence stanza, rewrite it.
                if (content.Contains("<presence") && MainController.Enabled)
                {
                    await PossiblyRewriteAndResendPresenceAsync(content, MainController.Status);
                }
                else if (content.Contains("41c322a1-b328-495b-a004-5ccd3e45eae8@eu1.pvp.net"))
                {
                    await MainController.HandleChatMessage(content);
                    // Don't send anything involving our fake user to chat servers
                }
                else
                {
                    await Outgoing.WriteAsync(bytes, 0, byteCount);
                }

                if (InsertedFakePlayer && !SentFakePlayerPresence)
                    await SendFakePlayerPresenceAsync();
            } while (Connected);
        }
        catch (Exception e)
        {
            Trace.WriteLine("Incoming errored.");
            Trace.WriteLine(e);
        }
        finally
        {
            OnConnectionErrored();
        }
    }

    private async Task OutgoingLoopAsync()
    {
        try
        {
            int byteCount;
            var bytes = new byte[8192 * 2];

            do
            {
                byteCount = await Outgoing.ReadAsync(bytes, 0, bytes.Length);
                if (byteCount == 0)
                    break;

                // Fast path: we only ever need to modify the packet that contains
                // the roster (to insert our fake player). Everything else is
                // forwarded raw without decoding.
                if (!InsertedFakePlayer && MightContain(bytes, byteCount, RosterMarker))
                {
                    var content = Encoding.UTF8.GetString(bytes, 0, byteCount);
                    const string roster = "<query xmlns='jabber:iq:riotgames:roster'>";
                    if (content.Contains(roster))
                    {
                        InsertedFakePlayer = true;
                        content = content.Insert(content.IndexOf(roster, StringComparison.Ordinal) + roster.Length,
                            "<item jid='41c322a1-b328-495b-a004-5ccd3e45eae8@eu1.pvp.net' name='&#9;Phantom Active!' subscription='both' puuid='41c322a1-b328-495b-a004-5ccd3e45eae8'>" +
                            "<group priority='9999'>Phantom</group>" +
                            "<state>online</state>" +
                            "<id name='&#9;Phantom Active!' tagline='...'/>" +
                            "<lol name='&#9;Phantom Active!'/>" +
                            "<platforms><riot name='&#9;Phantom Active' tagline='...'/></platforms>" +
                            "</item>");
                        var contentBytes = Encoding.UTF8.GetBytes(content);
                        await Incoming.WriteAsync(contentBytes, 0, contentBytes.Length);
                        continue;
                    }
                }

                await Incoming.WriteAsync(bytes, 0, byteCount);
            } while (Connected);
        }
        catch (Exception e)
        {
            Trace.WriteLine("Outgoing errored.");
            Trace.WriteLine(e);
        }
        finally
        {
            OnConnectionErrored();
        }
    }

    // Byte markers used for cheap substring pre-checks before decoding to UTF-8.
    private static readonly byte[] PresenceMarker = Encoding.UTF8.GetBytes("<presence");
    private static readonly byte[] FakePlayerMarker = Encoding.UTF8.GetBytes("41c322a1-b328-495b-a004-5ccd3e45eae8");
    private static readonly byte[] RosterMarker = Encoding.UTF8.GetBytes("jabber:iq:riotgames:roster");

    /// <summary>
    /// Cheap byte-level substring search so we can skip UTF-8 decoding for
    /// packets that clearly don't need to be inspected/rewritten.
    /// </summary>
    private static bool MightContain(byte[] haystack, int length, byte[] needle)
    {
        if (needle.Length == 0 || length < needle.Length)
            return false;

        var last = length - needle.Length;
        var first = needle[0];
        for (var i = 0; i <= last; i++)
        {
            if (haystack[i] != first)
                continue;

            var match = true;
            for (var j = 1; j < needle.Length; j++)
            {
                if (haystack[i + j] != needle[j])
                {
                    match = false;
                    break;
                }
            }

            if (match)
                return true;
        }

        return false;
    }

    private async Task PossiblyRewriteAndResendPresenceAsync(string content, string targetStatus)
    {
        try
        {
            LastPresence = content;
            var wrappedContent = "<xml>" + content + "</xml>";
            var xml = XDocument.Load(new StringReader(wrappedContent));

            if (xml.Root is null)
                return;
            if (xml.Root.HasElements is false)
                return;

            foreach (var presence in xml.Root.Elements())
            {
                if (presence.Name != "presence")
                    continue;
                if (presence.Attribute("to") is not null)
                {
                    if (MainController.ConnectToMuc)
                        continue;
                    presence.Remove();
                }

                if (targetStatus != "chat" ||
                    presence.Element("games")?.Element("league_of_legends")?.Element("st")?.Value != "dnd")
                {
                    presence.Element("show")?.ReplaceNodes(targetStatus);
                    presence.Element("games")?.Element("league_of_legends")?.Element("st")?.ReplaceNodes(targetStatus);
                }

                if (targetStatus == "chat")
                    continue;
                presence.Element("status")?.Remove();

                if (targetStatus == "mobile")
                {
                    presence.Element("games")?.Element("league_of_legends")?.Element("p")?.Remove();
                    presence.Element("games")?.Element("league_of_legends")?.Element("m")?.Remove();
                }
                else
                {
                    presence.Element("games")?.Element("league_of_legends")?.Remove();
                }

                // Remove Legends of Runeterra presence
                presence.Element("games")?.Element("bacon")?.Remove();

                // Remove 2XKO presence
                presence.Element("games")?.Element("lion")?.Remove();

                // Remove Riot Client presence
                presence.Element("games")?.Element("keystone")?.Remove();
                presence.Element("games")?.Element("riot_client")?.Remove();

                // The standalone TFT client publishes a separate game presence.
                presence.Element("games")?.Element("teamfighttactics")?.Remove();

                // Extracts current VALORANT from the user's own presence, so that we can show a fake
                // player with the proper version and avoid "Version Mismatch" from being shown.
                //
                // This isn't technically necessary, but people keep coming in and asking whether
                // the scary red text means Phantom Dancer doesn't work, so might as well do this and
                // get a slightly better user experience.
                if (ValorantVersion is null)
                {
                    var valorantBase64 = presence.Element("games")?.Element("valorant")?.Element("p")?.Value;
                    if (!string.IsNullOrWhiteSpace(valorantBase64))
                    {
                        var valorantPresence = Encoding.UTF8.GetString(Convert.FromBase64String(valorantBase64));
                        var valorantJson = JsonSerializer.Deserialize<JsonNode>(valorantPresence);
                        ValorantVersion = valorantJson?["partyPresenceData"]?["partyClientVersion"]?.GetValue<string>();
                        Trace.WriteLine("Found VALORANT version: " + ValorantVersion);
                        // only resend
                        if (InsertedFakePlayer && ValorantVersion is not null)
                            await SendFakePlayerPresenceAsync();
                    }
                }

                // Remove VALORANT presence
                presence.Element("games")?.Element("valorant")?.Remove();
            }

            var sb = new StringBuilder();
            var xws = new XmlWriterSettings
            {
                OmitXmlDeclaration = true, Encoding = Encoding.UTF8, ConformanceLevel = ConformanceLevel.Fragment,
                Async = true
            };
            using (var xw = XmlWriter.Create(sb, xws))
            {
                foreach (var xElement in xml.Root.Elements())
                    xElement.WriteTo(xw);
            }

            var bytes = Encoding.UTF8.GetBytes(sb.ToString());
            await Outgoing.WriteAsync(bytes, 0, bytes.Length);
        }
        catch (Exception e)
        {
            Trace.WriteLine(e);
            Trace.WriteLine("Error rewriting presence.");
        }
    }

    private async Task SendFakePlayerPresenceAsync()
    {
        SentFakePlayerPresence = true;
        // VALORANT requires a recent version to not display "Version Mismatch"
        var valorantPresence = Convert.ToBase64String(
            Encoding.UTF8.GetBytes("""
                                              {
                                               "isValid": true,
                                               "isIdle": false,
                                               "queueId": "competitive",
                                               "provisioningFlow": "Invalid",
                                               "partyId": "00000000-0000-0000-0000-000000000000",
                                               "partySize": 1,
                                               "maxPartySize": 5,
                                               "partyOwnerMatchScoreAllyTeam": 0,
                                               "partyOwnerMatchScoreEnemyTeam": 0,
                                               "premierPresenceData":
                                               {
                                                   "rosterId": "",
                                                   "rosterName": "Phantom is active. Ignore any version mismatch warnings.",
                                                   "rosterTag": "Phantom Active!",
                                                   "rosterType": "VCT",
                                                   "division": 0,
                                                   "score": 0,
                                                   "plating": 0,
                                                   "showAura": false,
                                                   "showTag": true,
                                                   "showPlating": false
                                               },
                                               "matchPresenceData":
                                               {
                                                   "sessionLoopState": "MENUS",
                                                   "provisioningFlow": "Invalid",
                                                   "matchMap": "",
                                                   "queueId": "competitive"
                                               },
                                               "partyPresenceData":
                                               {
                                                   "partyId": "00000000-0000-0000-0000-000000000000",
                                                   "isPartyOwner": true,
                                                   "partyState": "DEFAULT",
                                                   "partyAccessibility": "CLOSED",
                                                   "partyLFM": false,
                                                   "partyClientVersion": "{VERSION}",
                                                   "partyVersion": 1768830115681,
                                                   "partySize": 1,
                                                   "queueEntryTime": "0001.01.01-00.00.00",
                                                   "isPartyCrossPlayEnabled": false,
                                                   "isPlayerCrossPlayEnabled": false,
                                                   "partyPrecisePlatformTypes": 1,
                                                   "customGameName": "Phantom Active!",
                                                   "customGameTeam": "",
                                                   "maxPartySize": 5,
                                                   "tournamentId": "",
                                                   "rosterId": "",
                                                   "partyOwnerSessionLoopState": "MENUS",
                                                   "partyOwnerMatchMap": "",
                                                   "partyOwnerProvisioningFlow": "Invalid",
                                                   "partyOwnerMatchScoreAllyTeam": 0,
                                                   "partyOwnerMatchScoreEnemyTeam": 0
                                               },
                                               "playerPresenceData":
                                               {
                                                   "playerCardId": "893deca1-4123-9c1f-2985-aa9de74cb512",
                                                   "playerTitleId": "e3ca05a4-4e44-9afe-3791-7d96ca8f71fa",
                                                   "accountLevel": 999,
                                                   "competitiveTier": 0,
                                                   "leaderboardPosition": 0
                                               }
                                              }
                                   """.Replace("{VERSION}", ValorantVersion ?? "unknown"))
        );

        var randomStanzaId = Guid.NewGuid();
        var unixTimeMilliseconds = DateTimeOffset.Now.ToUnixTimeMilliseconds();

        var presenceMessage =
            $"<presence from='41c322a1-b328-495b-a004-5ccd3e45eae8@eu1.pvp.net/RC-Phantom' id='b-{randomStanzaId}'>" +
            "<games>" +
            $"<keystone><st>chat</st><s.t>{unixTimeMilliseconds}</s.t><s.p>keystone</s.p><pty/></keystone>" +
            $"<league_of_legends><st>chat</st><s.t>{unixTimeMilliseconds}</s.t><s.p>league_of_legends</s.p><s.c>live</s.c><p>{{&quot;pty&quot;:true}}</p></league_of_legends>" + // No Region s.r keeps it in the main "League" category rather than "Other Servers" in every region with "Group Games & Servers" active
            $"<valorant><st>chat</st><s.t>{unixTimeMilliseconds}</s.t><s.p>valorant</s.p><s.r>PC</s.r><p>{valorantPresence}</p><pty/></valorant>" +
            $"<bacon><st>chat</st><s.t>{unixTimeMilliseconds}</s.t><s.l>bacon_availability_online</s.l><s.p>bacon</s.p></bacon>" +
            "</games>" +
            "<show>chat</show>" +
            "<platform>riot</platform>" +
            "<status/>" +
            "</presence>";

        var bytes = Encoding.UTF8.GetBytes(presenceMessage);
        await Incoming.WriteAsync(bytes, 0, bytes.Length);
    }

    public async Task SendMessageFromFakePlayerAsync(string message)
    {
        if (!InsertedFakePlayer || !Connected)
            return;

        var stamp = DateTime.UtcNow.AddSeconds(1).ToString("yyyy-MM-dd HH:mm:ss.fff");

        var chatMessage =
            $"<message from='41c322a1-b328-495b-a004-5ccd3e45eae8@eu1.pvp.net/RC-Phantom' stamp='{stamp}' id='fake-{stamp}' type='chat'><body>{message}</body></message>";

        var bytes = Encoding.UTF8.GetBytes(chatMessage);
        await Incoming.WriteAsync(bytes, 0, bytes.Length);
    }

    public async Task UpdateStatusAsync(string newStatus)
    {
        if (string.IsNullOrEmpty(LastPresence) || !Connected)
            return;

        await PossiblyRewriteAndResendPresenceAsync(LastPresence, newStatus);
    }

    private void OnConnectionErrored()
    {
        Connected = false;
        ConnectionErrored?.Invoke(this, EventArgs.Empty);
    }
}
