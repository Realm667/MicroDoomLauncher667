using System.IO;
using System.IO.Compression;

namespace QZDL4;

internal sealed record DetectedRelease(string? Edition, string? Version);

internal static class IwadCatalog
{
    // Candidate filenames and identifying lumps from UZDoom 5.0.3 iwadinfo.txt.
    // Keep the launcher's existing aliases for names saved in profiles.
    private static readonly Dictionary<string, string> Names = new(StringComparer.OrdinalIgnoreCase)
    {
        ["doom"] = "DOOM",
        ["doom1"] = "DOOM Shareware",
        ["doomu"] = "The Ultimate DOOM",
        ["doom2"] = "DOOM II",
        ["doom2f"] = "DOOM II (France)",
        ["tnt"] = "TNT: Evilution",
        ["plutonia"] = "The Plutonia Experiment",
        ["doomxbox"] = "Doom Xbox Edition",
        ["doom2xbox"] = "Doom II Xbox Edition",
        ["doomunity"] = "Doom Unity Edition",
        ["doom2unity"] = "Doom II Unity Edition",
        ["doomkex"] = "Doom KEX Edition",
        ["doom2kex"] = "Doom II KEX Edition",
        ["bfgdoom"] = "Doom BFG Edition",
        ["doombfg"] = "Doom BFG Edition",
        ["bfgdoom2"] = "Doom II BFG Edition",
        ["doom2bfg"] = "Doom II BFG Edition",
        ["tntunity"] = "Final Doom: TNT Evilution (Unity)",
        ["tntkex"] = "Final Doom: TNT Evilution (KEX)",
        ["plutoniaunity"] = "Final Doom: The Plutonia Experiment (Unity)",
        ["plutoniakex"] = "Final Doom: The Plutonia Experiment (KEX)",
        ["doom_complete"] = "Doom Complete (WadSmoosh)",
        ["heretic"] = "Heretic",
        ["heretic1"] = "Heretic Shareware",
        ["hereticsr"] = "Heretic: Shadow of the Serpent Riders",
        ["hexen"] = "Hexen",
        ["hexdd"] = "Deathkings",
        ["hexendemo"] = "Hexen Demo",
        ["hexdemo"] = "Hexen Demo",
        ["strife1"] = "Strife",
        ["strife0"] = "Strife Demo",
        ["strife"] = "Strife",
        ["sve"] = "Strife: Veteran Edition",
        ["freedoom1"] = "Freedoom: Phase 1",
        ["freedoomu"] = "Freedoom: Phase 1",
        ["freedoom2"] = "Freedoom: Phase 2",
        ["freedoom"] = "Freedoom",
        ["freedm"] = "FreeDM",
        ["blasphem"] = "Blasphemer",
        ["blasphemer"] = "Blasphemer",
        ["hacx"] = "Hacx",
        ["hacx2"] = "Hacx 2.0",
        ["chex"] = "Chex Quest",
        ["chex3"] = "Chex Quest 3",
        ["chex3gzd-rc5"] = "Chex Quest 3",
        ["action2"] = "Action Doom 2: Urban Brawl",
        ["harm1"] = "Harmony",
        ["square"] = "The Adventures of Square",
        ["square1"] = "The Adventures of Square",
        ["delaweare"] = "Delaweare",
        ["rotwb"] = "Rise of the Wool Ball",
        ["rekkrsa"] = "REKKR",
        ["id1"] = "Legacy of Rust",
    };

    private const string DoomRegisteredLumps =
        "E1M1 E2M1 E2M2 E2M3 E2M4 E2M5 E2M6 E2M7 E2M8 E2M9 " +
        "E3M1 E3M2 E3M3 E3M4 E3M5 E3M6 E3M7 E3M8 E3M9 DPHOOF BFGGA0 HEADA1 CYBRA1 SPIDA1D1";

    // Apply specific signatures first. A single map marker is only sufficient in a base WAD.
    private static readonly IwadSignature[] Signatures =
    [
        new("Rise of the Wool Ball", "E3M6 B3DED WORLDMAP NUCLSKYM PLANETLE MEOWZEKI ZEKIINTR NOWAYBAC"),
        new("Delaweare", "TITLEMAP ROVEA0 GRLURD01 SQOUI01"),
        new("The Adventures of Square", "SQU-IWAD E1A1"),
        new("The Adventures of Square (Square-ware)", "SQU-SWE1 E1A1"),
        new("Harmony", "MAP01 0HAWK01 0CARA3 0NOSE1"),
        new("Hacx 2.0", "MAP01 HACX-E"),
        new("Hacx: Twitch’n Kill", "MAP01 HACX-R"),
        new("Action Doom 2: Urban Brawl", "MAP01 AD2LIB"),
        new("Chex Quest 3", "E1M1 CYCLA1 FLMBA1 MAPINFO"),
        new("Chex Quest", "E1M1 E4M1 W94_1 POSSH0M0"),
        new("Strife: Veteran Edition", "MAP35 I_RELB FXAA_F", requiresBaseGame: true),
        new("Strife: Quest for the Sigil", "MAP01 MAP33 ENDSTRF"),
        new("Strife: Teaser (New Version)", "MAP33 ENDSTRF INVCURS"),
        new("Strife: Teaser (Old Version)", "MAP33 ENDSTRF"),
        new("Hexen: Beyond Heretic", "TITLE MAP01 MAP40 WINNOWR"),
        new("Hexen: Deathkings of the Dark Citadel", "TITLE MAP60 CLUS1MSG", requiresBaseGame: true),
        new("Hexen Demo", "TITLE MAP01 WINNOWR"),
        new("Blasphemer", "E1M1 E2M1 TITLE BLASPHEM"),
        new("Heretic: Shadow of the Serpent Riders", "E1M1 E2M1 TITLE MUS_E1M1 EXTENDED"),
        new("Heretic Registered", "E1M1 E2M1 TITLE MUS_E1M1"),
        new("Heretic Shareware", "E1M1 TITLE MUS_E1M1"),
        new("FreeDM", "MAP01 FREEDM"),
        new("Freedoom: Phase 2", "MAP01 FREEDOOM"),
        new("Freedoom: Phase 1", "E1M1 E2M1 E3M1 FREEDOOM"),
        new("Freedoom: Demo Version", "E1M1 FREEDOOM"),
        new("Doom BFG Edition", DoomRegisteredLumps + " E4M2 DMENUPIC M_ACPT M_CAN M_EXITO M_CHG"),
        new("Doom KEX Edition", DoomRegisteredLumps + " E4M2 DMENUPIC GAMECONF"),
        new("Doom Unity Edition", DoomRegisteredLumps + " E4M2 DMENUPIC"),
        new("Doom Complete (WadSmoosh)", "SMOOSHED ANIMDEFS LANGUAGE MAPINFO ENDOOM M_DOOM TITLEPIC TEXTURES"),
        new("Doom Xbox Edition", DoomRegisteredLumps + " E4M2 E1M10 SEWERS"),
        new("The Ultimate Doom", DoomRegisteredLumps + " E4M2"),
        new("Doom Registered", DoomRegisteredLumps),
        new("Final Doom: TNT Evilution (Unity)", "MAP01 REDTNT2 DMAPINFO"),
        new("Final Doom: TNT Evilution (KEX)", "MAP01 REDTNT2 GAMECONF"),
        new("Final Doom: TNT Evilution", "MAP01 REDTNT2"),
        new("Final Doom: The Plutonia Experiment (Unity)", "MAP01 CAMO1 DMAPINFO"),
        new("Final Doom: The Plutonia Experiment (KEX)", "MAP01 CAMO1 GAMECONF"),
        new("Final Doom: The Plutonia Experiment", "MAP01 CAMO1"),
        new("Doom II BFG Edition", "MAP01 DMENUPIC M_ACPT M_CAN M_EXITO M_CHG"),
        new("Doom II KEX Edition", "MAP01 DMENUPIC GAMECONF"),
        new("Doom II Unity Edition", "MAP01 DMENUPIC"),
        new("Doom II Xbox Edition", "MAP01 MAP33 CWILV32"),
        new("Doom II: L’Enfer sur Terre", "MAP01 WIOBJ"),
    ];

    // SHA-1 fingerprints from Doom-Utils/iwad-patches, libretro-database's DOOM.dat,
    // UZDoom issue #1844, Freedoom releases, and Square packages with LANGUAGE.ver.
    private static readonly Dictionary<string, DetectedRelease> Releases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["fc0359e191bd257b3507863ae412ef3250515866"] = new("Doom Shareware", "1.0"),
        ["d4dc6806abd96bd93570c8df436fb6956e13d910"] = new("Doom Shareware", "1.1"),
        ["77ef34de7f13dc36b792fb82ed6805e9c1dc7afc"] = new("Doom Shareware", "1.2"),
        ["72caf585f7ce56861d25f8580c1cc82bf50abd1b"] = new("Doom Shareware", "1.25"),
        ["b4a8e93f1f9544210a173035a0b04c19eb283a2a"] = new("Doom Shareware", "1.4 Beta"),
        ["b559ba93d0a96e242eb6ded9deeedbd6f79d40fc"] = new("Doom Shareware", "1.5 Beta"),
        ["1437fc1ac25a17d5b3cef4c9d2f74e40cae3d231"] = new("Doom Shareware", "1.6 Beta"),
        ["81535778d0d4c0c7aa8616fbfd3607dfb3dfd643"] = new("Doom Shareware", "1.666"),
        ["c6612ac5a8ac2e2a1d707f9b2869af820efb7c50"] = new("Doom Shareware", "1.8"),
        ["5b2e249b9c5133ec987b3ea77596381dc0d6bc1d"] = new("Doom Shareware", "1.9"),
        ["89d934616c57fe974b06c2b37a9837853a89dbbc"] = new("Doom Alpha", "0.2"),
        ["df8ffe821a212d130ae48cf2c23721bd0ee6543b"] = new("Doom Alpha", "0.3"),
        ["5f78b23fbffc828f5863ecff7e908d556241ff45"] = new("Doom Alpha", "0.4"),
        ["d3648d720b5324ce3c7bf58cf019e395911d677e"] = new("Doom Alpha", "0.5"),
        ["692994db9579be4201730b9ac77797fae2111bde"] = new("Doom Press-Release Beta", null),
        ["df0040ccb29cc1622e74ceb3b7793a2304cca2c8"] = new("Doom Registered", "1.1"),
        ["b5f86a559642a2b3bdfb8a75e91c8da97f057fe6"] = new("Doom Registered", "1.2"),
        ["2e89b86859acd9fc1e552f587b710751efcffa8e"] = new("Doom Registered", "1.666"),
        ["2c8212631b37f21ad06d18b5638c733a75e179ff"] = new("Doom Registered", "1.8"),
        ["7742089b4468a736cadb659a7deca3320fe6dcbd"] = new("Doom Registered", "1.9"),
        ["9b07b02ab3c275a6a7570c3f73cc20d63a0e3833"] = new("The Ultimate Doom", "1.9"),
        ["e5ec79505530e151ff0e6f517f3ce1fd65969c46"] = new("Doom BFG Edition", null),
        ["f770111ca9eb6d49aead51fcbd398719b462e64b"] = new("Doom Unity Edition", "1.0"),
        ["08ab2507e1d525c4c06b6df4f6d5862568a6b009"] = new("Doom Unity Edition", "1.1"),
        ["2a8a1ce0f29497a2781b2902c76115fd60d8bbf8"] = new("Doom Unity Edition", "1.3"),
        ["997bae5e5a190c5bb3b1fb9e7e3e75b2da88cb27"] = new("Doom KEX Edition", "1.0"),
        ["87651324502044f9a6eed403e48853aa16c93e49"] = new("Doom KEX Edition", "1.1"),
        ["d6a9f0172eca101471128ec61be975361f2ad28e"] = new("Doom BFG Edition (Xbox 360)", null),
        ["117015379c529573510be08cf59810aa10bb934e"] = new("Doom PlayStation Network Edition", null),
        ["37de4510216eb3ce9a835dd939109443375d10c5"] = new("Doom Xbox Live Arcade Edition", null),
        ["1d1d4f69fe14fa255228d8243470678b1b4efdc5"] = new("Doom Xbox Edition", null),
        ["a89b39d91122882214c3088b8cd6b308713bd7c2"] = new("Doom Pocket PC Edition", null),
        ["23a3a8bfafcfdc7c481f282cf2a3d03e5f386d43"] = new("Doom Pocket PC Edition", null),
        ["a4ce5128d57cb129fdd1441c12b58245be55c8ce"] = new("Doom II (German)", "1.666"),
        ["6d559b7ceece4f5ad457415049711992370d520a"] = new("Doom II", "1.666"),
        ["70192b8d5aba65c7e633a7c7bcfe7e3e90640c97"] = new("Doom II", "1.7a"),
        ["78009057420b792eacff482021db6fe13b370dcc"] = new("Doom II", "1.7"),
        ["79c283b18e61b9a989cfd3e0f19a42ea98fda551"] = new("Doom II", "1.8"),
        ["d510c877031bbd5f3d198581a2c8651e09b9861f"] = new("Doom II: L’Enfer sur Terre", "1.8"),
        ["7ec7652fcfce8ddc6e801839291f0e28ef1d5ae7"] = new("Doom II", "1.9"),
        ["a59548125f59f6aa1a41c22f615557d3dd2e85a9"] = new("Doom II BFG Edition", null),
        ["9b39107b5bcfd1f989bcfe46f68dbc1f49222922"] = new("Doom II Unity Edition", "1.0"),
        ["b723882122e90b61a1d92a11dcfcf9cbf95a407e"] = new("Doom II Unity Edition", "1.1"),
        ["9574851209c9dfbede56db0dee0660ecd51e6150"] = new("Doom II Unity Edition", "1.3"),
        ["c745f04a6abc2e6d2a2d52382f45500dd2a260be"] = new("Doom II KEX Edition", "1.0"),
        ["2921cf667359fd3a80aba3c0cf62ab39297e7e9e"] = new("Doom II KEX Edition", "1.1"),
        ["f1b6ba94352d53f646b67c01d2da88c5c40e3179"] = new("Doom II PlayStation Network Edition (Europe)", null),
        ["b7ba1c68631023ea1aab1d7b9f7f6e9afc508f39"] = new("Doom II BFG Edition (PS3 / Xbox 360)", null),
        ["ca8db908a7c9fbac764f34c148f0bcc78d18553e"] = new("Doom II PlayStation Network Edition (North America)", null),
        ["2cda310805397ae44059bbcaed3cd602f4864a82"] = new("Doom II Tapwave Zodiac Edition", null),
        ["55e445badd63d8841ebea887910c26c62c7f525e"] = new("Doom II Xbox Live Arcade Edition", null),
        ["1c91d86cd8a2f3817227986503a6672a5e1613f0"] = new("Doom II Xbox Edition", null),
        ["9fbc66aedef7fe3bae0986cdb9323d2b8db4c9d3"] = new("Final Doom: TNT Evilution", "1.9"),
        ["4a65c8b960225505187c36040b41a40b152f8f3e"] = new("Final Doom: TNT Evilution (id Anthology)", null),
        ["503271390606ebded04a2cfaa1a4e249c0313a9d"] = new("Final Doom: TNT Evilution (Unity)", "1.0"),
        ["ca0f0495a6c2813b49620202774c56560d6d7621"] = new("Final Doom: TNT Evilution (Unity)", "1.3"),
        ["9820e2a3035f0cdd87f69a7d57c59a7a267c9409"] = new("Final Doom: TNT Evilution (KEX)", "1.0"),
        ["ab4e71e360a1e64e262d77a53e4bb202450d0f6e"] = new("Final Doom: TNT Evilution (KEX)", "1.1"),
        ["139e26d801a64b404b8d898defca10227a61867b"] = new("Final Doom: TNT Evilution (PS3 Classic Complete)", null),
        ["90361e2a538d2388506657252ae41aceeb1ba360"] = new("Final Doom: The Plutonia Experiment", "1.9"),
        ["f131cbe1946d7fddb3caec4aa258c83399c21e60"] = new("Final Doom: The Plutonia Experiment (id Anthology)", null),
        ["54e27b5791fbc5677bf7e83c1de3a92ea3ef935b"] = new("Final Doom: The Plutonia Experiment (Unity)", "1.0"),
        ["20fd23ee410c466b263a741bbd53bbef573ab47d"] = new("Final Doom: The Plutonia Experiment (Unity)", "1.3"),
        ["816c7c6b0098f66c299c9253f62bd908456efb63"] = new("Final Doom: The Plutonia Experiment (KEX)", "1.0"),
        ["fbcc140825b507ab88d844c6b1635c60c4b8bcd6"] = new("Final Doom: The Plutonia Experiment (KEX)", "1.1"),
        ["327f8c41ebd4138354e9fca63cebbbd1b9489749"] = new("Final Doom: The Plutonia Experiment (PS3 Classic Complete)", null),
        ["5ef073366e5ca523b26a529e843f05c4907c23a4"] = new("Heretic Shareware", "1.0"),
        ["b4c50ca9bea07f7c35250a1a11906091971c05ae"] = new("Heretic Shareware", "1.2"),
        ["e3d56700ecc3fefbd19cafba5bac3b115120d465"] = new("Heretic Shareware", "Wide Area Beta"),
        ["b5a6cc79cde48d97905b44282e82c4c966a23a87"] = new("Heretic Registered", "1.0"),
        ["a54c5d30629976a649119c5ce8babae2ddfb1a60"] = new("Heretic Registered", "1.2"),
        ["f489d479371df32f6d280a0cb23b59a35ba2b833"] = new("Heretic: Shadow of the Serpent Riders", "1.3"),
        ["1c74bbb19ac0609573a898b40b6f022ccb25d07e"] = new("Heretic KEX Edition", null),
        ["ac129c4331bf26f0f080c4a56aaa40d64969c98a"] = new("Hexen: Beyond Heretic", "1.0"),
        ["4b53832f0733c1e29e5f1de2428e5475e891af29"] = new("Hexen: Beyond Heretic", "1.1"),
        ["4343fbe5aef905ef6d077a1517a50c919e5cc906"] = new("Hexen: Beyond Heretic (Mac)", null),
        ["ae797f5fdce845be24a7a24dd5bfc3e762a17bbe"] = new("Hexen: Beyond Heretic (Retail Store Beta)", null),
        ["a2ee5bc0ac7d9249d8570dc2ee85dd74d2f29936"] = new("Hexen: Beyond Heretic (KEX)", null),
        ["fa89a2475855e43c7f7e3198d6e4c4bee23bfab9"] = new("Hexen Demo", "1.0"),
        ["f1015d659329733a237c00f2c6208243fa95e2f7"] = new("Hexen Demo", "Beta"),
        ["c2338e52c06c3a4925b9a9fb2c720252fe917c08"] = new("Hexen Demo (Mac)", null),
        ["c3065527d62b05a930fe75fe8181a64fb1982976"] = new("Hexen: Deathkings of the Dark Citadel", "1.0"),
        ["081f6a2024643b54ef4a436a85508539b6d20a1e"] = new("Hexen: Deathkings of the Dark Citadel", "1.1"),
        ["a20c58783cb082b3af1102631176d704061df320"] = new("Hexen: Deathkings of the Dark Citadel (KEX)", null),
        ["eb0f3e157b35c34d5a598701f775e789ec85b4ae"] = new("Strife: Quest for the Sigil", "1.0/1.1"),
        ["64c13b951a845ca7f8081f68138a6181557458d1"] = new("Strife: Quest for the Sigil", "1.2"),
        ["92a5fcff91fef9f55ce1da00c57e4aa933bd6f8d"] = new("Strife Teaser", "1.0"),
        ["bc0a110bf27aee89a0b2fc8111e2391ede891b8d"] = new("Strife Teaser", "1.1"),
        ["f0eb7233a2df53788b158b7e82a35c362609f606"] = new("Strife Teaser (Veteran Edition Beta)", null),
        ["7e16f596d79a225929337c223730125ea55469d4"] = new("Strife Teaser (Veteran Edition Beta)", null),
        ["4768b23a2d4778862e15a14ef744da121f711d5b"] = new("Strife: Veteran Edition", "1.0"),
        ["08ba56e6171cec65c10c9feff8705124e72421f3"] = new("Strife: Veteran Edition", "1.1"),
        ["539ff0d7d9971c2c33e663dca8072c629e177dfb"] = new("Strife: Veteran Edition", "1.2"),
        ["69d896243ec17059d7ffeb6448118ea5d2621253"] = new("Strife: Veteran Edition", "1.3"),
        ["b24ff7127da6cc44b61e8c6e551eaffacb674751"] = new("Strife: Veteran Edition (Switch)", "1.0"),
        ["eca9cff1014ce5081804e193588d96c6ddb35432"] = new("Chex Quest", "1.0"),
        ["f0581563604543060c1dce2f148fd74412adb8b8"] = new("Chex Quest 3", "1.4"),
        ["9cb3381c458170e3f1c783ce42f5bfecfea3c1ce"] = new("Chex Quest 3", "2.0 RC5"),
        ["9fd331b9d53006af1884e89eaeb97b17b8572b71"] = new("Hacx: Twitch’n Kill", "1.2"),
        ["bae5769b52f39e3461cf0fbcaffc4bf1e805107d"] = new("Hacx", "2.0 r61"),
        ["36db0eb476486fa56c43f24d9b23e9d8afdbbff5"] = new("Freedoom: Phase 1", "0.11.3"),
        ["e9bf428b73a04423ea7a0e9f4408f71df85ab175"] = new("Freedoom: Phase 1", "0.12.1"),
        ["97bb88094a51457a8dcad98c58be22a2d0fa9a37"] = new("Freedoom: Phase 1", "0.13.0"),
        ["0c03d1f754b98c53f292f66bc9505a29f47c6a9f"] = new("Freedoom: Phase 2", "0.11.3"),
        ["51c997f430dc12abba7888c2d83c237a8e0758a7"] = new("Freedoom: Phase 2", "0.12.1"),
        ["975f781e6d801c0a23e3caa33f70493efe68a880"] = new("Freedoom: Phase 2", "0.13.0"),
        ["7e979209685ff81f4d709e0926ba585a37d2e35a"] = new("FreeDM", "0.11.3"),
        ["61065a41a391cd2e4bff69488be36773754354ab"] = new("FreeDM", "0.12.1"),
        ["42c36e9d0610bf70c710ca79c7098ef3b1b00059"] = new("FreeDM", "0.13.0"),
        ["7fea92986e91e2f7d58e3bb7a34733ef8e0efd9d"] = new("Blasphemer", "0.1.5"),
        ["cb5b47301c3ea8e0eca38a819b83770b3889fdd1"] = new("Blasphemer", "0.1.7"),
        ["9d071480b3e882cce13fc9be627fb6ea2ec0c2eb"] = new("Blasphemer", "0.1.8"),
        ["0da97921963442f2b22959ab941744d815c4f50d"] = new("Action Doom 2: Urban Brawl", null),
        ["a4bd92bde933fccc1761d749a2a0ee855f436c83"] = new("The Adventures of Square", "2.1"),
        ["20b1485b72f810bf98c3af7dfa75e02abb06490d"] = new("The Adventures of Square (Square-ware)", "2.0"),
        ["cf1f2f508766666a88af165968001dcb6680141e"] = new("The Adventures of Square (Square-ware)", "2.1"),
        ["d7c5f9095fd5f1ebfe14ecd97ca31503e2a02964"] = new("Harmony", "1.1"),
        ["b1319702b200d95adf8da277fa237c7c0318a1b6"] = new("Delaweare", null),
        ["a9cc79f7383dffb5447da109b0bd9e283424cff2"] = new("Rise of the Wool Ball", "1.3"),
    };

    public static string? NameFor(string stem) => Names.GetValueOrDefault(stem);

    public static DetectedRelease? MatchHash(ReadOnlySpan<byte> sha1) =>
        Releases.GetValueOrDefault(Convert.ToHexString(sha1));

    public static HashSet<string> ArchiveLumps(ZipArchive archive) =>
        ArchiveLumps(archive.Entries.Where(entry => entry.Name.Length > 0).Select(entry => entry.FullName));

    public static HashSet<string> ArchiveLumps(IEnumerable<string> files) =>
        new(files.Select(file => Path.GetFileNameWithoutExtension(file)), StringComparer.OrdinalIgnoreCase);

    public static bool IsStandalone(HashSet<string> lumps, bool hasDoomMap)
    {
        if (!lumps.Contains("PLAYPAL"))
            return false;
        if (MatchSignature(lumps) is { } signature)
            return !signature.RequiresBaseGame;

        // UZDoom's fallback markers are also present in ordinary PWADs and pre-release Doom alphas.
        return hasDoomMap && lumps.Contains("COLORMAP") && lumps.Contains("PNAMES") && lumps.Contains("TEXTURE1");
    }

    public static string? Identify(HashSet<string> lumps, bool baseWad = false)
    {
        if (MatchSignature(lumps) is { } signature)
            return signature.Edition;
        if (baseWad && lumps.Contains("PLAYPAL") && lumps.Contains("COLORMAP") && lumps.Contains("PNAMES"))
        {
            if (lumps.Contains("E1M1"))
                return "Doom Shareware";
            if (lumps.Contains("MAP01"))
                return "Doom II";
        }

        return null;
    }

    private static IwadSignature? MatchSignature(HashSet<string> lumps) =>
        Signatures.FirstOrDefault(signature => signature.Lumps.All(lumps.Contains));

    private sealed class IwadSignature(string edition, string lumps, bool requiresBaseGame = false)
    {
        public string Edition { get; } = edition;
        public string[] Lumps { get; } = lumps.Split(' ');
        public bool RequiresBaseGame { get; } = requiresBaseGame;
    }
}
