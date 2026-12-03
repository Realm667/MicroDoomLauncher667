using System.IO;
using System.IO.Compression;

namespace QZDL4;

internal sealed record DetectedRelease(string? Edition, string? Version, string? BaseVersion = null);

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

    // IWAD versions from Doom Launcher 667, DoomLauncher.WinUI/Assets/iwad-hashes.json (ddb81af).
    private static readonly Dictionary<string, (long Size, DetectedRelease Release)> Releases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["2e89b86859acd9fc1e552f587b710751efcffa8e"] = (11159840, new("Doom Registered", "1.666")),
        ["2c8212631b37f21ad06d18b5638c733a75e179ff"] = (11159840, new("Doom Registered", "1.8")),
        ["89d934616c57fe974b06c2b37a9837853a89dbbc"] = (496250, new("Doom Alpha", "0.2 Alpha")),
        ["df8ffe821a212d130ae48cf2c23721bd0ee6543b"] = (1901322, new("Doom Alpha", "0.3 Alpha")),
        ["5f78b23fbffc828f5863ecff7e908d556241ff45"] = (2675669, new("Doom Alpha", "0.4 Alpha")),
        ["d3648d720b5324ce3c7bf58cf019e395911d677e"] = (3522207, new("Doom Alpha", "0.5 Alpha")),
        ["df0040ccb29cc1622e74ceb3b7793a2304cca2c8"] = (10396254, new("Doom Registered", "1.1")),
        ["b5f86a559642a2b3bdfb8a75e91c8da97f057fe6"] = (10399316, new("Doom Registered", "1.2")),
        ["9b07b02ab3c275a6a7570c3f73cc20d63a0e3833"] = (12408292, new("The Ultimate Doom", "1.9")),
        ["7742089b4468a736cadb659a7deca3320fe6dcbd"] = (11159840, new("Doom Registered", "1.9")),
        ["e5ec79505530e151ff0e6f517f3ce1fd65969c46"] = (12487824, new("The Ultimate Doom BFG Edition", "1.9", "1.9ud")),
        ["117015379c529573510be08cf59810aa10bb934e"] = (12474561, new("The Ultimate Doom PlayStation Network", "1.9", "1.9ud")),
        ["1d1d4f69fe14fa255228d8243470678b1b4efdc5"] = (12538385, new("The Ultimate Doom Xbox", "1.9", "1.9ud")),
        ["5b2e249b9c5133ec987b3ea77596381dc0d6bc1d"] = (4196020, new("Doom Shareware", "1.9")),
        ["7ec7652fcfce8ddc6e801839291f0e28ef1d5ae7"] = (14604584, new("Doom II", "1.9")),
        ["a59548125f59f6aa1a41c22f615557d3dd2e85a9"] = (14691821, new("Doom II BFG Edition", "1.9", "1.9")),
        ["9fbc66aedef7fe3bae0986cdb9323d2b8db4c9d3"] = (18195736, new("Final Doom: TNT Evilution", "1.9")),
        ["90361e2a538d2388506657252ae41aceeb1ba360"] = (17420824, new("Final Doom: Plutonia", "1.9")),
        ["b5a6cc79cde48d97905b44282e82c4c966a23a87"] = (11096488, new("Heretic", "1.0")),
        ["a54c5d30629976a649119c5ce8babae2ddfb1a60"] = (11095516, new("Heretic", "1.2")),
        ["f489d479371df32f6d280a0cb23b59a35ba2b833"] = (14189976, new("Heretic: Shadow of the Serpent Riders", "1.3")),
        ["fa89a2475855e43c7f7e3198d6e4c4bee23bfab9"] = (10644136, new("Hexen Demo", "1.0")),
        ["ac129c4331bf26f0f080c4a56aaa40d64969c98a"] = (20128392, new("Hexen", "1.0")),
        ["4b53832f0733c1e29e5f1de2428e5475e891af29"] = (20083672, new("Hexen", "1.1")),
        ["c3065527d62b05a930fe75fe8181a64fb1982976"] = (4429700, new("Hexen: Deathkings", "1.0")),
        ["081f6a2024643b54ef4a436a85508539b6d20a1e"] = (4440584, new("Hexen: Deathkings", "1.1")),
        ["64c13b951a845ca7f8081f68138a6181557458d1"] = (28377364, new("Strife: Quest for the Sigil", "1.2")),
        ["eca9cff1014ce5081804e193588d96c6ddb35432"] = (12361532, new("Chex Quest", "1.0")),
        ["a4d4d80626067a1f623577f1856de08e97731a73"] = (143201318, new("Action Doom 2: Urban Brawl", "1.0", "1.0")),
        ["0da97921963442f2b22959ab941744d815c4f50d"] = (209908382, new("Action Doom 2: Urban Brawl Reloaded", "1.2.1")),
        ["20b1485b72f810bf98c3af7dfa75e02abb06490d"] = (71463305, new("The Adventures of Square - Episodes 1 & 2", "2.0")),
        ["a4bd92bde933fccc1761d749a2a0ee855f436c83"] = (45202919, new("The Adventures of Square - Episodes 1 & 2", "2.1")),
        ["7fea92986e91e2f7d58e3bb7a34733ef8e0efd9d"] = (7502640, new("Blasphemer", "0.1.5")),
        ["cb5b47301c3ea8e0eca38a819b83770b3889fdd1"] = (20210180, new("Blasphemer", "0.1.7")),
        ["9d071480b3e882cce13fc9be627fb6ea2ec0c2eb"] = (20417448, new("Blasphemer", "0.1.8")),
        ["f0581563604543060c1dce2f148fd74412adb8b8"] = (19191031, new("Chex Quest 3", "1.4")),
        ["b1319702b200d95adf8da277fa237c7c0318a1b6"] = (83219726, new("Delaweare", "1.0.0.0")),
        ["fc0359e191bd257b3507863ae412ef3250515866"] = (4207819, new("Doom Shareware", "1.0")),
        ["a89b39d91122882214c3088b8cd6b308713bd7c2"] = (14445632, new("Doom (PocketPC)", "1.9", "1.9ud")),
        ["d4dc6806abd96bd93570c8df436fb6956e13d910"] = (4274218, new("Doom Shareware", "1.1")),
        ["77ef34de7f13dc36b792fb82ed6805e9c1dc7afc"] = (4225504, new("Doom Shareware", "1.2")),
        ["72caf585f7ce56861d25f8580c1cc82bf50abd1b"] = (4225460, new("Doom Shareware", "1.25")),
        ["b4a8e93f1f9544210a173035a0b04c19eb283a2a"] = (4261144, new("Doom Shareware", "1.4 Beta")),
        ["b559ba93d0a96e242eb6ded9deeedbd6f79d40fc"] = (4271324, new("Doom Shareware", "1.5 Beta")),
        ["1437fc1ac25a17d5b3cef4c9d2f74e40cae3d231"] = (4211660, new("Doom Shareware", "1.6 Beta")),
        ["81535778d0d4c0c7aa8616fbfd3607dfb3dfd643"] = (4234124, new("Doom Shareware", "1.666")),
        ["c6612ac5a8ac2e2a1d707f9b2869af820efb7c50"] = (4196020, new("Doom Shareware", "1.8")),
        ["87651324502044f9a6eed403e48853aa16c93e49"] = (12996515, new("The Ultimate Doom KEX", "1.1")),
        ["f1b6ba94352d53f646b67c01d2da88c5c40e3179"] = (14603212, new("Doom II PlayStation Network (Europe)", "1.9", "1.9")),
        ["b7ba1c68631023ea1aab1d7b9f7f6e9afc508f39"] = (14677988, new("Doom II Xbox 360 BFG Edition", "1.9", "1.9")),
        ["ca8db908a7c9fbac764f34c148f0bcc78d18553e"] = (14599800, new("Doom II PlayStation Network (USA)", "1.9", "1.9")),
        ["2921cf667359fd3a80aba3c0cf62ab39297e7e9e"] = (14951361, new("Doom II KEX", "1.1")),
        ["2cda310805397ae44059bbcaed3cd602f4864a82"] = (14639397, new("Doom II Tapwave Zodiac", "1.2")),
        ["b723882122e90b61a1d92a11dcfcf9cbf95a407e"] = (14685607, new("Doom II Unity", "1.1")),
        ["6d559b7ceece4f5ad457415049711992370d520a"] = (14943400, new("Doom II", "1.666")),
        ["a4ce5128d57cb129fdd1441c12b58245be55c8ce"] = (14824716, new("Doom II (German)", "1.666")),
        ["78009057420b792eacff482021db6fe13b370dcc"] = (14612688, new("Doom II", "1.7")),
        ["70192b8d5aba65c7e633a7c7bcfe7e3e90640c97"] = (14612688, new("Doom II", "1.7a")),
        ["79c283b18e61b9a989cfd3e0f19a42ea98fda551"] = (14612688, new("Doom II", "1.8")),
        ["55e445badd63d8841ebea887910c26c62c7f525e"] = (14685034, new("Doom II Xbox Live Arcade", "1.9", "1.9")),
        ["1c91d86cd8a2f3817227986503a6672a5e1613f0"] = (14683458, new("Doom II Xbox", "1.9", "1.9")),
        ["139e26d801a64b404b8d898defca10227a61867b"] = (18222568, new("Final Doom: TNT Evilution PlayStation Network (USA)", "1.9", "1.9")),
        ["4a65c8b960225505187c36040b41a40b152f8f3e"] = (18654796, new("Final Doom: TNT Evilution id Anthology", "1.9")),
        ["ab4e71e360a1e64e262d77a53e4bb202450d0f6e"] = (18507237, new("Final Doom: TNT Evilution KEX", "1.1")),
        ["503271390606ebded04a2cfaa1a4e249c0313a9d"] = (18434452, new("Final Doom: TNT Evilution Unity", "1.0")),
        ["327f8c41ebd4138354e9fca63cebbbd1b9489749"] = (17417800, new("Final Doom: Plutonia PlayStation Network (USA)", "1.9", "1.9")),
        ["f131cbe1946d7fddb3caec4aa258c83399c21e60"] = (18240172, new("Final Doom: Plutonia id Anthology", "1.9")),
        ["fbcc140825b507ab88d844c6b1635c60c4b8bcd6"] = (17704206, new("Final Doom: Plutonia KEX", "1.1")),
        ["54e27b5791fbc5677bf7e83c1de3a92ea3ef935b"] = (17421754, new("Final Doom: Plutonia Unity", "1.0")),
        ["61065a41a391cd2e4bff69488be36773754354ab"] = (21824448, new("Freedoom - FreeDM", "0.12.1")),
        ["42c36e9d0610bf70c710ca79c7098ef3b1b00059"] = (22218796, new("Freedoom - FreeDM", "0.13.0")),
        ["e9bf428b73a04423ea7a0e9f4408f71df85ab175"] = (27284988, new("Freedoom - Phase 1", "0.12.1")),
        ["97bb88094a51457a8dcad98c58be22a2d0fa9a37"] = (28795076, new("Freedoom - Phase 1", "0.13.0")),
        ["51c997f430dc12abba7888c2d83c237a8e0758a7"] = (28544132, new("Freedoom - Phase 2", "0.12.1")),
        ["975f781e6d801c0a23e3caa33f70493efe68a880"] = (28787748, new("Freedoom - Phase 2", "0.13.0")),
        ["9fd331b9d53006af1884e89eaeb97b17b8572b71"] = (19321722, new("Hacx: Twitch’n Kill", "1.2")),
        ["bae5769b52f39e3461cf0fbcaffc4bf1e805107d"] = (51079920, new("Hacx 2.0", "2.0-r61")),
        ["d7c5f9095fd5f1ebfe14ecd97ca31503e2a02964"] = (58396393, new("Harmony", "1.1")),
        ["1c74bbb19ac0609573a898b40b6f022ccb25d07e"] = (24912360, new("Heretic (KEX)", "1.0.4575.0")),
        ["f1015d659329733a237c00f2c6208243fa95e2f7"] = (10615976, new("Hexen - Beyond Heretic (Beta) Shareware", "1.0", "1.0")),
        ["4343fbe5aef905ef6d077a1517a50c919e5cc906"] = (21078584, new("Hexen Mac", "1.1")),
        ["c2338e52c06c3a4925b9a9fb2c720252fe917c08"] = (13596228, new("Hexen - Beyond Heretic (Mac Edition) Shareware", null)),
        ["ae797f5fdce845be24a7a24dd5bfc3e762a17bbe"] = (20428208, new("Hexen Beta", "Beta")),
        ["a2ee5bc0ac7d9249d8570dc2ee85dd74d2f29936"] = (26668322, new("Hexen - Beyond Heretic (KEX)", "2.0")),
        ["a20c58783cb082b3af1102631176d704061df320"] = (4639055, new("Hexen - Deathkings of the Dark Citadel (KEX)", "2.0")),
        ["a9cc79f7383dffb5447da109b0bd9e283424cff2"] = (20592999, new("Rise Of The Wool Ball", "1.3")),
        ["eb0f3e157b35c34d5a598701f775e789ec85b4ae"] = (28372168, new("Strife: Quest for the Sigil", "1.1")),
        ["92a5fcff91fef9f55ce1da00c57e4aa933bd6f8d"] = (10493652, new("Strife: Teaser (Old Version)", "1.0")),
        ["bc0a110bf27aee89a0b2fc8111e2391ede891b8d"] = (9934413, new("Strife: Teaser (New Version)", "1.1")),
        ["4768b23a2d4778862e15a14ef744da121f711d5b"] = (102621358, new("Strife - Veteran Edition", "1.0")),
        ["08ba56e6171cec65c10c9feff8705124e72421f3"] = (102621358, new("Strife - Veteran Edition", "1.1")),
        ["539ff0d7d9971c2c33e663dca8072c629e177dfb"] = (102407969, new("Strife - Veteran Edition", "1.2")),
        ["d6a9f0172eca101471128ec61be975361f2ad28e"] = (12474561, new("The Ultimate Doom (BFG Edition) (Xbox 360)", "1.9", "1.9ud")),
        ["08ab2507e1d525c4c06b6df4f6d5862568a6b009"] = (12468955, new("The Ultimate Doom Unity", "1.1")),
        ["37de4510216eb3ce9a835dd939109443375d10c5"] = (12475196, new("The Ultimate Doom Xbox Live Arcade", "1.9", "1.9ud")),
        ["23a3a8bfafcfdc7c481f282cf2a3d03e5f386d43"] = (0, new("The Ultimate Doom Pocket PC", null)),
        ["f770111ca9eb6d49aead51fcbd398719b462e64b"] = (0, new("The Ultimate Doom Unity", "1.0")),
        ["2a8a1ce0f29497a2781b2902c76115fd60d8bbf8"] = (12702921, new("The Ultimate Doom Unity", "1.3")),
        ["997bae5e5a190c5bb3b1fb9e7e3e75b2da88cb27"] = (0, new("The Ultimate Doom KEX", "1.0")),
        ["9b39107b5bcfd1f989bcfe46f68dbc1f49222922"] = (0, new("Doom II Unity", "1.0")),
        ["9574851209c9dfbede56db0dee0660ecd51e6150"] = (14802843, new("Doom II Unity", "1.3")),
        ["c745f04a6abc2e6d2a2d52382f45500dd2a260be"] = (0, new("Doom II KEX", "1.0")),
        ["5066833da047117241cdda05a708b009eb266c91"] = (0, new("Final Doom: TNT Evilution PlayStation Network (Europe)", null)),
        ["ca0f0495a6c2813b49620202774c56560d6d7621"] = (18529884, new("Final Doom: TNT Evilution Unity", "1.3")),
        ["9820e2a3035f0cdd87f69a7d57c59a7a267c9409"] = (0, new("Final Doom: TNT Evilution KEX", "1.0")),
        ["85c3517434135a5886111b324955f9288c01046c"] = (0, new("Final Doom: Plutonia PlayStation Network (Europe)", null)),
        ["20fd23ee410c466b263a741bbd53bbef573ab47d"] = (17517186, new("Final Doom: Plutonia Unity", "1.3")),
        ["816c7c6b0098f66c299c9253f62bd908456efb63"] = (0, new("Final Doom: Plutonia KEX", "1.0")),
        ["9cb3381c458170e3f1c783ce42f5bfecfea3c1ce"] = (9577278, new("Chex Quest 3", "2.0")),
        ["692994db9579be4201730b9ac77797fae2111bde"] = (5468456, new("Doom Beta", "Press-Release Beta")),
        ["d510c877031bbd5f3d198581a2c8651e09b9861f"] = (14607420, new("Doom II (French)", "1.8")),
        ["5ef073366e5ca523b26a529e843f05c4907c23a4"] = (5120300, new("Heretic Shareware", "1.0")),
        ["b4c50ca9bea07f7c35250a1a11906091971c05ae"] = (5120920, new("Heretic Shareware", "1.2")),
        ["e3d56700ecc3fefbd19cafba5bac3b115120d465"] = (4095992, new("Heretic Wide Area Beta", "1.0", "1.0")),
        ["3ea8429890c3fe5455783575598d52ff4a72758d"] = (21824448, new("Freedoom - FreeDM", "0.12.0")),
        ["351a207b5fe520ea618bc8659d176f4c39047d20"] = (27284988, new("Freedoom - Phase 1", "0.12.0")),
        ["18c6ef3f269a80feed16eb46c7577d29d4209098"] = (28552112, new("Freedoom - Phase 2", "0.12.0")),
        ["7e979209685ff81f4d709e0926ba585a37d2e35a"] = (21112116, new("Freedoom - FreeDM", "0.11.3")),
        ["36db0eb476486fa56c43f24d9b23e9d8afdbbff5"] = (23578720, new("Freedoom - Phase 1", "0.11.3")),
        ["0c03d1f754b98c53f292f66bc9505a29f47c6a9f"] = (29102220, new("Freedoom - Phase 2", "0.11.3")),
        ["05348a5c7801d61cce779940f3e7015e16aadcf4"] = (21103364, new("Freedoom - FreeDM", "0.11.2")),
        ["7931a41e6b1c6b7c701ab16d7355e7685f96b1cc"] = (23559728, new("Freedoom - Phase 1", "0.11.2")),
        ["26fba39016c26cf58756aa2cbf715a34f83857d3"] = (29093468, new("Freedoom - Phase 2", "0.11.2")),
        ["884c0c67a062780c40d7264215c3e7c858ea19ef"] = (21103512, new("Freedoom - FreeDM", "0.11.1")),
        ["f81e8bb84000daecd682abf95357cf55fb57fbb7"] = (23553928, new("Freedoom - Phase 1", "0.11.1")),
        ["8b4385450d3c622ca7aae3d00c7e15829da264cf"] = (29091820, new("Freedoom - Phase 2", "0.11.1")),
        ["09e952395598de163ecd60d846d1ad8f06567e8e"] = (21188712, new("Freedoom - FreeDM", "0.11")),
        ["25110745824a107f80b078cf368a1045661df3b5"] = (29135072, new("Freedoom - Phase 2", "0.11")),
        ["9e38dcc0d1e9fbd20382ba19a6bdf11f7a2b0502"] = (23463640, new("Freedoom - Phase 1", "0.11")),
        ["cffed419b55732a5dd2ec3366c1ae655471b9414"] = (19127900, new("Freedoom - FreeDM", "0.10.1")),
        ["ffcc7f7b568a7864d1a11a8d724b97127ea3c688"] = (21493744, new("Freedoom - Phase 1", "0.10.1")),
        ["cf3b383245f05bd655a1d2f1c177d0d5837aac26"] = (29182140, new("Freedoom - Phase 2", "0.10.1")),
        ["f1058e38ee3d02ffbbb3ecd5bbced9035ecd330e"] = (19128320, new("Freedoom - FreeDM", "0.10")),
        ["b9ea49cac933202f3fd58f90a7510b0807ba05a5"] = (21493744, new("Freedoom - Phase 1", "0.10")),
        ["f2f03b807057d07adb7091a0e8cdd6290760a8cf"] = (29182560, new("Freedoom - Phase 2", "0.10")),
        ["aa71fa61170a021de121fdfceeb80ed08b042b32"] = (18880132, new("Freedoom - FreeDM", "0.9")),
        ["b510054f277c3ec786648c1b8bcb9065b802b52a"] = (20165884, new("Freedoom - Phase 1", "0.9")),
        ["c6df51fa16a0502db77b4eb165155bc56e78dde3"] = (30426864, new("Freedoom - Phase 2", "0.9")),
        ["79068841f057f1b403415964b9c84a5759b5faa6"] = (13431132, new("Freedoom - FreeDM", "0.7")),
        ["13ef440dba4aaf8e3cbf77d6993bfdbbc8f7531d"] = (9799976, new("Freedoom - FreeDM", "0.6.4")),
        ["456e2506d1955076760f195213df82c4fe92cab2"] = (12075544, new("BlasphDM", "0.1.8")),
        ["441ef3e9c686a42a869def84a3199bb0ad4a8431"] = (11786512, new("BlasphDM", "0.1.7")),
        ["f0c2d303c4858871debf632bb99569a7831fba73"] = (15727420, new("BlasphDM", "0.1.5 (Release 0.1.6)")),
        ["9a580a2f1a86e42fab70a4176e7a7f5fce81c51c"] = (22719500, new("Blasphemer", "0.1.5 (Release 0.1.6)")),
        ["4a879cfde445ca6601c5f32f0b73b83c7d1600ff"] = (9000060, new("Blasphemer", "0.1.2")),
        ["9d250fb59d9aaacbdf16b8bf195a6a7ac33e1d0c"] = (7318960, new("Blasphemer", "0.1.3")),
        ["92226b3b248b9d658e27cb3e6530d599f8c6ea91"] = (7318960, new("Blasphemer", "0.1.3b")),
        ["c4f6b3553012481c9ee5924cc1c129a6564c5bea"] = (21014962, new("Blasphemer", "0.1.4")),
        ["5204462358e24adfb1290bf310cc6d55b3fc8845"] = (18627052, new("Chex Quest 3", "1.0.3")),
        ["cfe235f50b7a7a0c965951dab970b79238e142d7"] = (18461611, new("Chex Quest 3", "1.0.4")),
        ["e93b73ce5f68e21d9e4fb60f3838b5abddb0aacb"] = (18458493, new("Chex Quest 3", "1.0.5")),
        ["00b1d5e6d1baad22fbcfbc857f6bd6b36859728b"] = (18513724, new("Chex Quest 3", "1.1")),
        ["992cf6491994cdab59879262df74d229b4db9b90"] = (18708791, new("Chex Quest 3", "1.2")),
        ["ef27173d01180f7732e2cd74b5f75ba8153aa278"] = (19258591, new("Chex Quest 3", "1.3")),
        ["8ac5ef886f85dcf6ff385cb6ec4ae8f03353beae"] = (9577278, new("Chex Quest 3", "2.0 RC5")),
        ["3430fd04fea5dc99ca914ed437053fc125adf8d1"] = (4202664, new("Freedoom: Demo Version", "0.1")),
        ["175c3549f9dd38836c8479e1dcc81377b83ecefe"] = (4802456, new("Freedoom: Demo Version", "0.2")),
        ["2f121750a6ca88700dfc5a624f969cec8f46784b"] = (4940392, new("Freedoom: Demo Version", "0.3")),
        ["3aca37c9069a8d96c13e4ed530ccab513aa724b5"] = (5477945, new("Freedoom: Demo Version", "0.4")),
        ["88dc44d6e9639f54abc919201f3109435d019fcb"] = (5458580, new("Freedoom: Demo Version", "0.4.1")),
        ["4f8e6aecf1c6eb9cd6ea128c44268a032788f6e0"] = (5719684, new("Freedoom: Demo Version", "0.5")),
        ["fb2ff600f492e49f54aa7fb5c4b6ac3e7c1bd233"] = (5582992, new("Freedoom: Demo Version", "0.6")),
        ["d0bca71923e4ec9e4edf3cf913af5e95643a16fa"] = (5742816, new("Freedoom: Demo Version", "0.6.1")),
        ["c18eb7e3e3abaa76ece34380516c32fccea7b0c7"] = (5742816, new("Freedoom: Demo Version", "0.6.2")),
        ["fa834f8b99326c4b9372e804d68eb493f1dfa5ec"] = (11080240, new("Freedoom - Phase 1", "0.6.4")),

        // Additional Micro Doom Launcher fingerprints.
        ["f0eb7233a2df53788b158b7e82a35c362609f606"] = (0, new("Strife Teaser (Veteran Edition Beta)", null)),
        ["7e16f596d79a225929337c223730125ea55469d4"] = (0, new("Strife Teaser (Veteran Edition Beta)", null)),
        ["69d896243ec17059d7ffeb6448118ea5d2621253"] = (0, new("Strife: Veteran Edition", "1.3")),
        ["b24ff7127da6cc44b61e8c6e551eaffacb674751"] = (0, new("Strife: Veteran Edition (Switch)", "1.0")),
        ["cf1f2f508766666a88af165968001dcb6680141e"] = (0, new("The Adventures of Square (Square-ware)", "2.1")),
    };

    public static string? NameFor(string stem) => Names.GetValueOrDefault(stem);

    public static DetectedRelease? MatchHash(ReadOnlySpan<byte> sha1, long size) =>
        Releases.TryGetValue(Convert.ToHexString(sha1), out var entry) && (entry.Size == 0 || entry.Size == size)
            ? entry.Release
            : null;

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
