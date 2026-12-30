namespace XingShuRuntime.Utilities;

// For every skin whose pictures were replaced, all editions from the oldest on. The months are those in which the wiki got the
// large picture, no matter how it was cropped, and not always those in which the game did. "UT_Hero_Card" is the large picture, "Card2" that of the waiting room,
// "ThinCard" and "RolePhoto" are small ones, "Bust" is for a fight. The number behind the size of one that the game shows now is
// how large it is packed in 3.3.0. An edition is said to have been in use in an earlier version where the size there tells so.
internal static partial class PortraitEditions
{
    private static readonly PortraitEdition[][] Table =
    {
        new[]
        {
            new PortraitEdition("2026-04", "和后一版只差蝴蝶结和腰侧") { Pictures = new[]
            {
                new PortraitPicture("UT_Hero_Card_107_02_sfw", "archive/6/6e/20260913105213%21UT_Hero_Card_107_02_sfw.png", "a454784d1430738cb0dab1daed43eb6c778bd282b056b695a4077903ba54c92b", 891583),
                new PortraitPicture("UT_Hero_Card2_107_02_sfw", "b/bf/hpyurkd5kx1cphl2rnfn1hclwxsja72.png", "d6d1b56c3fd5bf1054db0d0b4c0d4a5c914b1dffd52f15f8e1342aad68b8a874", 352812),
                new PortraitPicture("UT_Hero_RolePhoto_107_02_sfw", "3/3c/7w4663j4l7huwwyzji4egdb3kz1a9ov.png", "ff7498f98feb9f13ce07447ff3b5ca151c2efc7a8fce19da94f63fcffd1d1d5c", 107186),
            } },
            new PortraitEdition("3.1 版本", "游戏 3.1 版本时在用") { Pictures = new[]
            {
                new PortraitPicture("UT_Hero_Card_107_02_sfw", "archive/6/6e/20261013090645%21UT_Hero_Card_107_02_sfw.png", "d16fd5f3164332f1885ee84a692fd22bdfd74a120341d2edcf767fc8765b4a09", 901613),
                new PortraitPicture("UT_Hero_Card2_107_02_sfw", "b/bf/hpyurkd5kx1cphl2rnfn1hclwxsja72.png", "d6d1b56c3fd5bf1054db0d0b4c0d4a5c914b1dffd52f15f8e1342aad68b8a874", 352812),
                new PortraitPicture("UT_Hero_RolePhoto_107_02_sfw", "3/3c/7w4663j4l7huwwyzji4egdb3kz1a9ov.png", "ff7498f98feb9f13ce07447ff3b5ca151c2efc7a8fce19da94f63fcffd1d1d5c", 107186),
            } },
            new PortraitEdition("2026-09", "") { Now = true, Pictures = new[]
            {
                new PortraitPicture("UT_Hero_Card_107_02_sfw", "archive/6/6e/20261013090404%21UT_Hero_Card_107_02_sfw.png", "721123be537b3238a2afd523f655d518d9e0c9a19bdf210fb84ab990ab9b7e4a", 799543, 454863),
            } },
        },
        new[]
        {
            new PortraitEdition("2024-06", "游戏 3.1 版本时在用") { Pictures = new[]
            {
                new PortraitPicture("UT_Hero_Card_107_Max_sfw", "archive/0/04/20260913105213%21UT_Hero_Card_107_Max_sfw.png", "49adb49ca9c469d574888b5d9a1eaf3637d83367ca2ee42f4de33e91c4e99b7c", 792149),
                new PortraitPicture("UT_Hero_Card2_107_Max_sfw", "9/90/0pli33xjwg1lr4m9l786gl2erfdepq8.png", "0a57efda2ba65658d700a5cceb243c346a16e79ba7e64e0aef2bb9948b6a869e", 341794),
            } },
            new PortraitEdition("2026-09", "") { Now = true, Pictures = new[]
            {
                new PortraitPicture("UT_Hero_Card_107_Max_sfw", "archive/0/04/20261013090407%21UT_Hero_Card_107_Max_sfw.png", "c2b0a4723891e3ea3ae7a886eb7b25250ff6c76acd3a3b59e2923f3ec39ecf50", 693029, 405096),
            } },
        },
        new[]
        {
            new PortraitEdition("2024-06", "") { Scale = 1.028f, X = -24f, Y = -16f, Wide = 900, High = 1332, Pictures = new[]
            {
                new PortraitPicture("UT_Hero_Card_108_sfw", "archive/4/44/20260416110052%21UT_Hero_Card_108_sfw.png", "a6494819e5a811aee48657374fd149f545303ec9235207ea4a669b4b7eb98fdb", 615473),
                new PortraitPicture("UT_Hero_Card2_108_sfw", "archive/d/d1/20260512061801%21UT_Hero_Card2_108_sfw.png", "8f520642542467521605294b02c31b81c81facf83d263f6f992ea649b0a6cb5b", 279084),
                new PortraitPicture("UT_Hero_RolePhoto_108_sfw", "e/e1/qtevfmo4ah96i981bwj78lkqy3ks6k6.png", "5d040dcbdf4c84ee87a61a4eb07789976021695592e5293bb0aab2fdb4351c66", 99158),
            } },
            new PortraitEdition("仅等待室", "只找到等待室的图") { Pictures = new[]
            {
                new PortraitPicture("UT_Hero_Card2_108_sfw", "archive/d/d1/20260512062132%21UT_Hero_Card2_108_sfw.png", "cdb08a5ff52b521e344afa5fc70db4ac6e8edd803543b326e66fc5713afbf457", 314709),
            } },
            new PortraitEdition("2026-04", "") { Now = true, Pictures = new[]
            {
                new PortraitPicture("UT_Hero_Card_108_sfw", "4/44/ppj2if1wu2bovxjpy532ozyqy0fhcix.png", "262c8e8b2818de31bfdbf2d0e2f7dfb15566d1b2ea51c05d42b65ebd60b21f6d", 832158, 454738),
                new PortraitPicture("UT_Hero_Card2_108_sfw", "d/d1/1zojfd5jy2hllpg6lk5lpez33jp9d11.png", "5ddb007893ea8b95811c2804ac47c11e5c78688e0a4f0a0803f702938140423e", 325511, 171498),
            } },
        },
        new[]
        {
            new PortraitEdition("2025-06", "") { Pictures = new[]
            {
                new PortraitPicture("UT_Hero_Card_108_02_sfw", "archive/3/3f/20260416110048%21UT_Hero_Card_108_02_sfw.png", "b18d324ebac839a0851a6d4853a5963f0a48a3955bea16b39407ab040d3a619a", 811547),
                new PortraitPicture("UT_Hero_Card2_108_02_sfw", "archive/3/3d/20260512062135%21UT_Hero_Card2_108_02_sfw.png", "b9d7503b834626654b5e3b44acd1824b7542f7637dc7a1d629820d4ba519966b", 333434),
                new PortraitPicture("UT_Hero_RolePhoto_108_02_sfw", "2/23/rviwzej8s864opky85kqc51imkwan8x.png", "1b8dd5f10b077b204780a9655f9b069f8f0123faa9d29a7a34e2ef09027d5e9d", 120449),
                new PortraitPicture("UT_Hero_ThinCard_108_02_sfw", "6/6c/fvfkkzd00q5m4y8b2e84gobe455ajwm.png", "fbd0bf71f6ceefd5e5642ae7a03f6e9c36bf77bb0a1e97f26bc363c76054d357", 73065),
            } },
            new PortraitEdition("2026-04", "") { Now = true, Pictures = new[]
            {
                new PortraitPicture("UT_Hero_Card_108_02_sfw", "3/3f/lr6421p7yv55bmd9feyjpq7z0l3ao5w.png", "d94e8ab240687d17f94530041745c9be9a97f1741f79af9e387ac6359cc0ba8d", 820658, 484026),
                new PortraitPicture("UT_Hero_Card2_108_02_sfw", "3/3d/stxprfg0xwn1ij5alv380h22bmnq3wp.png", "dfac5e10767b0e69f8e14f30ec8ac0c7f58361baf6044e606216842d601aaaa8", 344266, 198589),
            } },
        },
        new[]
        {
            new PortraitEdition("2025-06", "") { Pictures = new[]
            {
                new PortraitPicture("UT_Hero_Card_108_03_sfw", "archive/3/3e/20261013090410%21UT_Hero_Card_108_03_sfw.png", "64e953c154627cf50062a72a39068c6cfd040fc21cea2571e4703ba6e2f7cb80", 1034832),
                new PortraitPicture("UT_Hero_Card2_108_03_sfw", "archive/b/b8/20260512061756%21UT_Hero_Card2_108_03_sfw.png", "427263d7180ec3c55699727119bd0343fb3254730df9328ac1a12ba649fb4d7b", 319049),
                new PortraitPicture("UT_Hero_RolePhoto_108_03_sfw", "archive/d/d2/20260731071512%21UT_Hero_RolePhoto_108_03_sfw.png", "f54ea61dfc45dae6f320eedd197f7a07cb9bb4669f3cb046c0410c3490992904", 93743),
            } },
            new PortraitEdition("2026-10", "等待室的图 2026-05 已传到 bwiki") { Pictures = new[]
            {
                new PortraitPicture("UT_Hero_Card_108_03_sfw", "archive/3/3e/20261015040320%21UT_Hero_Card_108_03_sfw.png", "3961caa0b3bf5b5e6427d9e81415ec9d316422e6db50ca2edd01859e5dcf9810", 1084816),
                new PortraitPicture("UT_Hero_Card2_108_03_sfw", "b/b8/jy30rwz83nvf56j70zjndiv3hl7uv75.png", "1cfb80963b8768ebe7152f07e65d319dd3d3f40fb8523d788e955b622bef464a", 309555),
                new PortraitPicture("UT_Hero_RolePhoto_108_03_sfw", "archive/d/d2/20260731071512%21UT_Hero_RolePhoto_108_03_sfw.png", "f54ea61dfc45dae6f320eedd197f7a07cb9bb4669f3cb046c0410c3490992904", 93743),
            } },
            new PortraitEdition("2026-10", "") { Now = true, Pictures = new[]
            {
                new PortraitPicture("UT_Hero_Card_108_03_sfw", "3/3e/a1bo04kdkd8ad0occ561a8z6xbo50u3.png", "fac378d87f3a3651e04f7aab09a28f328eaaac8af13794d75f2a5c74e2460f66", 935000, 516504),
                new PortraitPicture("UT_Hero_RolePhoto_108_03_sfw", "d/d2/rpeolxho4g4ivfuxn4qvc53gfxk8a7b.png", "3f624df7066827736a68ec6527a9affb682a3e1962d9de0279fb36f5cd3d25be", 95422, 51322),
            } },
        },
        new[]
        {
            new PortraitEdition("2024-06", "") { Pictures = new[]
            {
                new PortraitPicture("UT_Hero_Card_108_Max_sfw", "archive/2/24/20260416110051%21UT_Hero_Card_108_Max_sfw.png", "c2d317ba5cfbb0b4b834e87fe3da73ff94cdea059dc0fb0c52d64f74fb650b5b", 1932428),
                new PortraitPicture("UT_Hero_Card2_108_Max_sfw", "archive/0/0c/20260512062130%21UT_Hero_Card2_108_Max_sfw.png", "527a71504dadde9437dd11b32f8087c50d05cb6cb2b715895f888790acc5b324", 390865),
                new PortraitPicture("UT_Hero_RolePhoto_108_Max_sfw", "8/8d/0x7kpz58rdaqkb9ovi3lrq0ixvi4xzj.png", "4879c4a7fa484720bc201baa65eb9b01bad2df7d2050faf911c920b8afa63a1e", 116757),
                new PortraitPicture("UT_Hero_ThinCard_108_Max_sfw", "2/2b/8eykoaqlr8ntbecjzoh9jaqfq3guqdw.png", "0ef1383f8ea5d72fa452b1b30d83a7c561481197d8030c2938c4feef52c01cd6", 70710),
            } },
            new PortraitEdition("2026-04", "游戏 3.1 版本时在用") { Pictures = new[]
            {
                new PortraitPicture("UT_Hero_Card_108_Max_sfw", "archive/2/24/20260913105214%21UT_Hero_Card_108_Max_sfw.png", "4e9029bbe75ef0d68a96f8a152e1cbfe06e09ab663fcbc6911e1f50affa2336a", 1908758),
                new PortraitPicture("UT_Hero_Card2_108_Max_sfw", "0/0c/n6suy1336vorp4ul8mnkn846cd03p86.png", "809dee207a8f5b15d935e8720d6da9a93a4e15ee89d282c7c42b1587a92080fa", 410132),
                new PortraitPicture("UT_Hero_RolePhoto_108_Max_sfw", "8/8d/0x7kpz58rdaqkb9ovi3lrq0ixvi4xzj.png", "4879c4a7fa484720bc201baa65eb9b01bad2df7d2050faf911c920b8afa63a1e", 116757),
            } },
            new PortraitEdition("2026-09", "") { Now = true, Pictures = new[]
            {
                new PortraitPicture("UT_Hero_Card_108_Max_sfw", "archive/2/24/20261013090411%21UT_Hero_Card_108_Max_sfw.png", "8395d7e570a624bff111916fe594d6f74d05dacac55e4bb5b02c313c97e0494e", 1651252, 1062091),
            } },
        },
        new[]
        {
            new PortraitEdition("2024-06", "") { Pictures = new[]
            {
                new PortraitPicture("UT_Hero_Card_112_01_sfw", "archive/3/30/20260416110052%21UT_Hero_Card_112_01_sfw.png", "1bb13961e590b4da75188de449e2ee2a355b821d77076323a4a5b41fff7594b3", 1081817),
                new PortraitPicture("UT_Hero_Card2_112_01_sfw", "archive/7/78/20260512062133%21UT_Hero_Card2_112_01_sfw.png", "86ae4f09e3deb1ee91907ba241cf903b99e00a1d15d014cfa53ad3aaf0809c55", 333339),
                new PortraitPicture("UT_Hero_ThinCard_112_01_sfw", "2/2f/rm12n1ws9wjva9zqc6333jz1qb83svu.png", "04ecd4b1777a6ea62398f94c4d3fc385a1334908384b54e6663d94d79e492f3f", 63715),
            } },
            new PortraitEdition("2026-04", "和后一版几乎一样") { Pictures = new[]
            {
                new PortraitPicture("UT_Hero_Card_112_01_sfw", "archive/3/30/20261013090416%21UT_Hero_Card_112_01_sfw.png", "82341d0b3e55677efc6cdba21b583b198b62de2fecb79650fe31934a73e4b92b", 1094378),
                new PortraitPicture("UT_Hero_Card2_112_01_sfw", "7/78/7ba53comlukennbdgka5viiwgukrdy6.png", "e838a59ed94fd7654c25c38ffd5d33fde4e718e0163e260f134c3b8e896c253a", 314802),
                new PortraitPicture("UT_Hero_RolePhoto_112_01_sfw", "4/48/jx9d1fyvw9px3sh32yg0209yhg9pbh9.png", "c34697ea7f18de1257a9055a16ce5694bd9288c00eb732ee4ac21bfebdfb5378", 95748),
            } },
            new PortraitEdition("2026-10", "") { Now = true, Pictures = new[]
            {
                new PortraitPicture("UT_Hero_Card_112_01_sfw", "3/30/dtrsav7zjbj470vck92w89r41xcxn65.png", "479d7d300c54e0582e8e6d9efeb33a505632a61a5f60fed13be6d77f43a46762", 1098530, 647540),
                new PortraitPicture("UT_Hero_Card2_112_01_sfw", "7/78/7ba53comlukennbdgka5viiwgukrdy6.png", "e838a59ed94fd7654c25c38ffd5d33fde4e718e0163e260f134c3b8e896c253a", 314802, 186667),
                new PortraitPicture("UT_Hero_RolePhoto_112_01_sfw", "4/48/jx9d1fyvw9px3sh32yg0209yhg9pbh9.png", "c34697ea7f18de1257a9055a16ce5694bd9288c00eb732ee4ac21bfebdfb5378", 95748, 61626),
            } },
        },
        new[]
        {
            new PortraitEdition("2025-06", "") { Pictures = new[]
            {
                new PortraitPicture("UT_Hero_Card_112_02_sfw", "archive/4/41/20260416110053%21UT_Hero_Card_112_02_sfw.png", "45c829267a8515f5cd319f0371b4106c80a23f78a33a35e2cd8c726567006ea7", 1086301),
                new PortraitPicture("UT_Hero_Card2_112_02_sfw", "archive/5/57/20260512061814%21UT_Hero_Card2_112_02_sfw.png", "02fdb25afa591bd138c6a9dd486f4c00a5526e0b855c20e051458702d65ce894", 359165),
                new PortraitPicture("UT_Hero_RolePhoto_112_02_sfw", "7/7d/mzitltzson38q0gxyu1x5azc8jv0wj7.png", "7066b7ed90ba570080c44423d3fa86ad3aa6309fa2639c7ef44cc9cb6ada2911", 118891),
                new PortraitPicture("UT_Hero_ThinCard_112_02_sfw", "1/14/sfnuk5jer076244tcft5btm3aa1te6v.png", "8794be4dd58478517a7ac4bae755baff826f040524cbe50c1a995ea603c25f50", 67533),
            } },
            new PortraitEdition("仅等待室", "只找到等待室的图") { Pictures = new[]
            {
                new PortraitPicture("UT_Hero_Card2_112_02_sfw", "archive/5/57/20260512062135%21UT_Hero_Card2_112_02_sfw.png", "6177ce4951bc73acb8eefc89d9db6be85a4fe2dfafc50e67d6d55fb5384f784d", 341579),
            } },
            new PortraitEdition("2026-04", "") { Now = true, Pictures = new[]
            {
                new PortraitPicture("UT_Hero_Card_112_02_sfw", "4/41/kcbranfjgqs9w1zq8ymj85aam6j65on.png", "2b8273d8ac4e7008350d3add6a236cc6011d6de530d1e32b2d6a0435022d0be4", 915926, 534764),
                new PortraitPicture("UT_Hero_Card2_112_02_sfw", "5/57/555to14s43fi5hnx1n7skdblb4qb1uh.png", "13333fbd8dc0062b4bf7f36295c8049f8dc097e23cfc1d27f9c664ee032989c6", 296440, 164895),
            } },
        },
        new[]
        {
            new PortraitEdition("2026-06", "游戏 3.2 版本早期在用，等待室仍为现用图") { Pictures = new[]
            {
                new PortraitPicture("UT_Hero_Card_112_03_sfw", "archive/0/02/20260913105215%21UT_Hero_Card_112_03_sfw.png", "3ae7c8a3bb328f456d19100345cdc9ff48bd4e3350e91e7362e699c735dc3f03", 1169891),
            } },
            new PortraitEdition("2026-09", "") { Now = true, Pictures = new[]
            {
                new PortraitPicture("UT_Hero_Card_112_03_sfw", "0/02/0y8x2ffb8tgw2c23w4y16rnzi4qrb9z.png", "9aef838196d54b2bacd719f14ba7e80e276cec732a0a7a73bb29468d11bf6a2a", 1036953, 659507),
            } },
        },
        new[]
        {
            new PortraitEdition("2024-06", "和正常版几乎一样") { Pictures = new[]
            {
                new PortraitPicture("UT_Hero_Card_112_Max_sfw", "archive/c/cb/20260416110055%21UT_Hero_Card_112_Max_sfw.png", "47c5075297a214f98d379a47759e7de1cb581595e980fa30b8c9bcdb6c79feac", 964008),
                new PortraitPicture("UT_Hero_Card2_112_Max_sfw", "archive/3/32/20260512062132%21UT_Hero_Card2_112_Max_sfw.png", "eabcb2bef700d7188c7cc0430c3e3492064374d0fe30ae685aea908080799368", 305197),
            } },
            new PortraitEdition("2026-04", "") { Now = true, Pictures = new[]
            {
                new PortraitPicture("UT_Hero_Card_112_Max_sfw", "c/cb/brxo3z9py36dzxd3vfoklytmgtl3u6h.png", "fcc580093ef3ed3ff1cbc6f29cc699714f1b864db73a379a1af077b427745e31", 950099, 539605),
                new PortraitPicture("UT_Hero_Card2_112_Max_sfw", "3/32/a5uel51dcv3orhr1jq7wlkj1p0gc3u7.png", "bfc1dd50db23ac584804603c1de2ab590e3ff85b79739dafa18c31d8f3bb8421", 344021, 194115),
                new PortraitPicture("UT_Hero_RolePhoto_112_Max_sfw", "c/cd/pkrjcip08m74fbkgi1aseby7eltimfa.png", "11225c03c3e3e8a4da5702a9c441d4e9248c8394c122326d552dd50f835ff563", 96005, 58562),
            } },
        },
        new[]
        {
            new PortraitEdition("2026-04", "未找到等待室的图，仍为现用图") { Pictures = new[]
            {
                new PortraitPicture("UT_Hero_Card_113_01_sfw", "archive/d/d6/20261013090419%21UT_Hero_Card_113_01_sfw.png", "a255673296b900985c91cb3ff399202f4d20b4cf35ec40785bf429607a1f1626", 494437),
            } },
            new PortraitEdition("2026-10", "") { Now = true, Pictures = new[]
            {
                new PortraitPicture("UT_Hero_Card_113_01_sfw", "d/d6/tqd90xrq6ogfktzh6rcg83sx18o72j5.png", "c498f1d6e2b3c0b45c180f9a149d224ec656869f44dee0dc3c9de461f7f7ab37", 471992, 295772),
                new PortraitPicture("UT_Hero_Card2_113_01_sfw", "2/20/1mhln2kjxbdorb9a8471pu00eekjktl.png", "23d3d3ccbfa15ea3345ac92c12553a2b59e9b2c2c2956bc4036049dd9b277d2d", 278007, 168898),
                new PortraitPicture("UT_Hero_RolePhoto_113_01_sfw", "3/30/0oz8wo9xaovy0aeqrh1gju0qtas1u7d.png", "7c98489e8ad5cfebf2958ef292c4f4f4df657e22356321a423b186921a832eb5", 86170, 53648),
            } },
        },
        new[]
        {
            new PortraitEdition("2025-06", "未找到等待室的图，仍为现用图") { Pictures = new[]
            {
                new PortraitPicture("UT_Hero_Card_113_02_sfw", "archive/f/f1/20260416110057%21UT_Hero_Card_113_02_sfw.png", "402ad03b6e8e9a2a44b68a26fe13cfdcbe1f9f50931079097b4455f829f77d28", 1281733),
            } },
            new PortraitEdition("2026-04", "") { Now = true, Pictures = new[]
            {
                new PortraitPicture("UT_Hero_Card_113_02_sfw", "f/f1/qynokb7i8maqxfbe02m0yufrxusg1sr.png", "e28031c33dc0f0fcc8b31f0460bfb9e68ebd9a70aaf554ffa06bad2742870c38", 1238151, 740005),
                new PortraitPicture("UT_Hero_Card2_113_02_sfw", "8/8f/qs3btzf331q3qifed07j8kryhsf3r9z.png", "49f280a4a71735ffbec8e6d1f26267334cb82daa0ec0bf7e83dab77231b42921", 332451, 185501),
                new PortraitPicture("UT_Hero_RolePhoto_113_02_sfw", "f/f3/ej47clw011ildbxejhytn3lxh3se5z7.png", "8cf67642fd680b97449d27dc3ccc827ccd4e4f66bb8a3b915ab260ed213b6785", 102487, 60715),
            } },
        },
        new[]
        {
            new PortraitEdition("2024-06", "") { Scale = 1f, X = -8f, Y = -36f, Wide = 1140, High = 1120, Pictures = new[]
            {
                new PortraitPicture("UT_Hero_Card_114_sfw", "archive/9/9e/20260123074945%21UT_Hero_Card_114_sfw.png", "134acb56adaae51a2cecd200f9a5e1f33dee7c31765ead370b223e34d0c5cd79", 939374),
                new PortraitPicture("UT_Hero_Card2_114_sfw", "archive/c/c0/20260512061822%21UT_Hero_Card2_114_sfw.png", "82548d4b58806aeb3e901d76439a67916a5c275466cadf1925cb51cbd06e10ac", 349892),
                new PortraitPicture("UT_Hero_RolePhoto_114_sfw", "6/6e/iw6p8n0zam50hv96si57xd33hwcfc3g.png", "1e64c2b1118a8969f2f4ad4a8c8cebe5d00948dd44dacf1433dfcf4c90199b9e", 104217),
            } },
            new PortraitEdition("2026-01", "") { Scale = 1f, X = -8f, Y = -36f, Wide = 1120, High = 1740, Pictures = new[]
            {
                new PortraitPicture("UT_Hero_Card_114_sfw", "archive/9/9e/20260416110058%21UT_Hero_Card_114_sfw.png", "42e2fb85892341dd2b6f976060f826ea3bdb180884fbc7a8ac6bd3b641fe57d8", 1131662),
                new PortraitPicture("UT_Hero_Card2_114_sfw", "archive/c/c0/20260512062131%21UT_Hero_Card2_114_sfw.png", "048dfc002852d2be5b9692a5be81ab2614adcd3d3544eaa28e7ee58ac097a9ad", 349089),
            } },
            new PortraitEdition("2026-04", "") { Now = true, Pictures = new[]
            {
                new PortraitPicture("UT_Hero_Card_114_sfw", "9/9e/0ijdwyuorsb2qq4ntqlbcsoe01fvhnw.png", "c225a8ca06f861134cfb5c67d87cbfa0f400470f4954ae517a39371e80628fa5", 1039053, 626280),
                new PortraitPicture("UT_Hero_Card2_114_sfw", "c/c0/mej3xtc2qfvoef3lcw1qewcvc4r0xyn.png", "ac6aeb4efbc74f884eb4fbf2224c268bf9350892da257641905d35fb2d516b61", 358197, 201944),
            } },
        },
        new[]
        {
            new PortraitEdition("2025-06", "") { Pictures = new[]
            {
                new PortraitPicture("UT_Hero_Card_114_01_sfw", "archive/8/85/20260416110057%21UT_Hero_Card_114_01_sfw.png", "09ac8451581414395b0f5ad4b432cf12aa232e74d7576bf3b07e1c36a0485218", 904420),
                new PortraitPicture("UT_Hero_Card2_114_01_sfw", "archive/c/c7/20260512062130%21UT_Hero_Card2_114_01_sfw.png", "4444024896e5ac141d75a81301fea1887b03a7c10eaf2bef5960cb4bd85df40e", 362692),
                new PortraitPicture("UT_Hero_RolePhoto_114_01_sfw", "f/fb/abowyka5zgdwhqh6ibqr1i5pcms29aw.png", "675d5ea9c8134a97ce630216e2965aad5b0d74ce7b4db5d1725fe0602f3479de", 122248),
                new PortraitPicture("UT_Hero_ThinCard_114_01_sfw", "1/12/7yz1lrpba1bgm7tdx4wjp9cyxw5xny0.png", "a6a27f3ad8cf225756c4f714308c0f502e40425306b26b2f82129504a50aba61", 69753),
            } },
            new PortraitEdition("2026-04", "") { Now = true, Pictures = new[]
            {
                new PortraitPicture("UT_Hero_Card_114_01_sfw", "8/85/kec2isjmznlknjm7y1dpyf7qr0tibi0.png", "a61a3af1fe061ea0515fc38b7d0466256461ff41578169e1a75bd51098316e1e", 880049, 521285),
                new PortraitPicture("UT_Hero_Card2_114_01_sfw", "c/c7/bt4919ippxflagfwedt649qvnsbwyr2.png", "94a4e68b49241345c479a494995b79543d539b2d2ca17fa6cf6c52fc3bd96ad5", 359015, 199588),
            } },
        },
        new[]
        {
            new PortraitEdition("2026-04", "") { Pictures = new[]
            {
                new PortraitPicture("UT_Hero_Card_115_Max_sfw", "archive/7/70/20260913105218%21UT_Hero_Card_115_Max_sfw.png", "1886becdb3e88855f1c45acad1d82187ee8af7f838480ed17cee5e5e193cb698", 1151556),
                new PortraitPicture("UT_Hero_Card2_115_Max_sfw", "6/6d/ko3c777eruuqo6ddg26vmtcossbkpvu.png", "3542d8fb08898aa795b2727eee22b31f46229dab2a8062e2f892047bef1b5175", 331403),
                new PortraitPicture("UT_Hero_RolePhoto_115_Max_sfw", "0/0f/2lwwptylgihaxd7qkcsgen2qmqp0gkd.png", "5c294a78298b5516134d3fffcedc00f6b055796996d587147a667f1e67fafaf0", 89180),
            } },
            new PortraitEdition("3.1 版本", "游戏 3.1 版本时在用") { Pictures = new[]
            {
                new PortraitPicture("UT_Hero_Card_115_Max_sfw", "archive/7/70/20261013090648%21UT_Hero_Card_115_Max_sfw.png", "182c6b5f8b75570872cda1ef25b802c1492d2b3dd809e267c05e944af8b364ed", 1128496),
                new PortraitPicture("UT_Hero_Card2_115_Max_sfw", "6/6d/ko3c777eruuqo6ddg26vmtcossbkpvu.png", "3542d8fb08898aa795b2727eee22b31f46229dab2a8062e2f892047bef1b5175", 331403),
                new PortraitPicture("UT_Hero_RolePhoto_115_Max_sfw", "0/0f/2lwwptylgihaxd7qkcsgen2qmqp0gkd.png", "5c294a78298b5516134d3fffcedc00f6b055796996d587147a667f1e67fafaf0", 89180),
            } },
            new PortraitEdition("2026-09", "") { Now = true, Pictures = new[]
            {
                new PortraitPicture("UT_Hero_Card_115_Max_sfw", "archive/7/70/20261013090428%21UT_Hero_Card_115_Max_sfw.png", "4a3a353d04e897465ea5d2daebb1cc12e500bfa573517be4f9f0b4993ed1e9d9", 1121339, 700971),
            } },
        },
        new[]
        {
            new PortraitEdition("2025-06", "") { Pictures = new[]
            {
                new PortraitPicture("UT_Hero_Card_116_01_sfw", "archive/0/08/20260416110104%21UT_Hero_Card_116_01_sfw.png", "8dd6e4c0af59bf91b6ae6e9db1f602fdc764cc725790f0f04b018a4ecf80b8c2", 978734),
                new PortraitPicture("UT_Hero_Card2_116_01_sfw", "archive/6/60/20260512061826%21UT_Hero_Card2_116_01_sfw.png", "86074fd04e8143a0819bc8e7c3893fa3a2a6b1643691d987d2084e1d73173fed", 324228),
                new PortraitPicture("UT_Hero_RolePhoto_116_01_sfw", "5/5d/b5j22ggq29ws4u1ml8ienvd0d24rv9v.png", "78cd6dad7cc0b8bbf465b3027f6c7ca67258ce99832882bd14f5734e1acdf1e4", 103500),
            } },
            new PortraitEdition("仅等待室", "只找到等待室的图") { Pictures = new[]
            {
                new PortraitPicture("UT_Hero_Card2_116_01_sfw", "archive/6/60/20260512062134%21UT_Hero_Card2_116_01_sfw.png", "582b6dc2c3aadb4652572e0d4517f506a688c9609463f91e4232bf2e9edcc01c", 333466),
            } },
            new PortraitEdition("2026-04", "") { Now = true, Pictures = new[]
            {
                new PortraitPicture("UT_Hero_Card_116_01_sfw", "0/08/a6vuxsm6yfsbju3czy5oivg60uz4clu.png", "2bf4e7149eed7e88214ded169b26cc89a4c67c681ff275a76b64293497073f0f", 959521, 574024),
                new PortraitPicture("UT_Hero_Card2_116_01_sfw", "6/60/pzjdfkn04vx6bq7ai8hqgp2vmjs9k1b.png", "b289775ff9d7a0c52c15aeb1313ac48434adcfde228922665ae78e6d9957ee1c", 340767, 195512),
            } },
        },
        new[]
        {
            new PortraitEdition("2026-04", "游戏 3.1 版本时在用") { Pictures = new[]
            {
                new PortraitPicture("UT_Hero_Card_117_02_sfw", "archive/f/f4/20260913105219%21UT_Hero_Card_117_02_sfw.png", "24347a6374d82503f3f1c188b0f09ce914281d43bd941cf915ffd0360e606194", 826664),
                new PortraitPicture("UT_Hero_Card2_117_02_sfw", "8/83/qfuukzaoav2v98aw8t5loas8q1cu3qe.png", "ff6b3891ae22167e97e2f4b9c824c482ad7f578b834fd36b624bf4e80a673b4f", 341616),
            } },
            new PortraitEdition("2026-09", "") { Now = true, Pictures = new[]
            {
                new PortraitPicture("UT_Hero_Card_117_02_sfw", "archive/f/f4/20261013090433%21UT_Hero_Card_117_02_sfw.png", "67711f2f3718e524c16bab4c08e7e7d539cf38fb54b778f7490b22e9f25d4878", 700980, 439364),
            } },
        },
        new[]
        {
            new PortraitEdition("2026-04", "") { Pictures = new[]
            {
                new PortraitPicture("UT_Hero_Card_117_Max_sfw", "archive/0/00/20261013090434%21UT_Hero_Card_117_Max_sfw.png", "08fc73dc79e23d77ecd31cfcbd764348e85a07233cde5068307525de6c71f53f", 2056104),
                new PortraitPicture("UT_Hero_Card2_117_Max_sfw", "archive/9/9f/20260512062251%21UT_Hero_Card2_117_Max_sfw.png", "a2c4dba0d89af98cd5ad3caaa2365a97e48854d3cc572c589006dfbeceb4a858", 366693),
            } },
            new PortraitEdition("2026-10", "") { Now = true, Pictures = new[]
            {
                new PortraitPicture("UT_Hero_Card_117_Max_sfw", "0/00/bf0pypaiosadz623u4o0so7du7psayu.png", "26bec564a7b5e3643b6f49b7fda8e03d8755a0ba2aec493e89bdbbb975be9def", 2076427, 1365498),
                new PortraitPicture("UT_Hero_Card2_117_Max_sfw", "9/9f/r84vbzhovcor4d3glfsoujy0i3g9luc.png", "c521ff3c2a4ad9f30bfb162d6855553c57ef1a91bbdb9c93a431c430b7ee6ca2", 394594, 231173),
                new PortraitPicture("UT_Hero_RolePhoto_117_Max_sfw", "1/10/sggrui9xv3fr51jht9qind9bgm1jnmu.png", "3d08007ce8c0ff571edbe22dfef52d736d6aa3106b516cdd9a469306935d8370", 108484, 64128),
            } },
        },
        new[]
        {
            new PortraitEdition("2026-09", "游戏 3.1 版本时在用") { Pictures = new[]
            {
                new PortraitPicture("UT_Hero_Card_120_02_sfw", "archive/8/88/20260913105220%21UT_Hero_Card_120_02_sfw.png", "3220857b8de72210d45f76959e1be4b0e594faf4d3db0cbc0794caff6ca34cda", 1739760),
                new PortraitPicture("UT_Hero_Card2_120_02_sfw", "2/25/nuh7mmd7rbqx3x20n2l2as066ejmi3d.png", "9b72c4d3db52f23f3432391d0b8463ee58635c585bf9b58a60cafd1cc2899744", 366202),
                new PortraitPicture("UT_Hero_RolePhoto_120_02_sfw", "8/80/8bei6y31tcftp8np0wn38ok7zwje9mn.png", "25a79910ea9f3bc038ff8f34ff0be6328b048a9525fa67d4d4a354e01b9bc13b", 106699),
            } },
            new PortraitEdition("2026-09", "") { Now = true, Pictures = new[]
            {
                new PortraitPicture("UT_Hero_Card_120_02_sfw", "archive/8/88/20261013090440%21UT_Hero_Card_120_02_sfw.png", "a98052514bc3ab80a8a440b5a2794116339be8b7ac17e1b44df59d40b15b6099", 1450826, 991695),
            } },
        },
        new[]
        {
            new PortraitEdition("仅等待室", "只找到等待室的图") { Pictures = new[]
            {
                new PortraitPicture("UT_Hero_Card2_120_03_sfw", "archive/e/ea/20260512062134%21UT_Hero_Card2_120_03_sfw.png", "0ed48f874b89526f3cbc6a93ed420e574380b7d06c1383d790b9cfb632757184", 281241),
            } },
            new PortraitEdition("2026-04", "") { Now = true, Pictures = new[]
            {
                new PortraitPicture("UT_Hero_Card2_120_03_sfw", "e/ea/383xbfkpsnror5x338zvd2kkj555bl4.png", "422dcd816cb5b308619f220b871270bc9d380c85b4804b7df44b0150b4e43aaa", 291242, 153931),
                new PortraitPicture("UT_Hero_RolePhoto_120_03_sfw", "3/3b/qzl5chgbxo7038uokd8tf68icezr5tq.png", "f0b6ebed04bf1bb12206a810c05e2c63cad1e0460a3b9229bc01157140416642", 83440, 54201),
            } },
        },
        new[]
        {
            new PortraitEdition("仅等待室", "只找到等待室的图") { Pictures = new[]
            {
                new PortraitPicture("UT_Hero_Card2_121_01_sfw", "archive/6/60/20260512062137%21UT_Hero_Card2_121_01_sfw.png", "5a94ca07e8a536de71a5bab0fdd883e03af97978e78fc8d4c17d9fed6588b974", 329389),
            } },
            new PortraitEdition("2026-04", "和后一版几乎一样") { Pictures = new[]
            {
                new PortraitPicture("UT_Hero_Card_121_01_sfw", "archive/6/61/20261013090444%21UT_Hero_Card_121_01_sfw.png", "19b308a6395d58d7221a9a6af604f8d52dca4fa3dc36ce549bfc887299394b0b", 778752),
                new PortraitPicture("UT_Hero_Card2_121_01_sfw", "6/60/88o6j2y6c8iv4hnf8tgwt19z3js4vwt.png", "bceb8e7609c57369dc3e17ae5e7044e527b216dd1817c411a254667b8fe6b379", 344777),
            } },
            new PortraitEdition("2026-10", "") { Now = true, Pictures = new[]
            {
                new PortraitPicture("UT_Hero_Card_121_01_sfw", "6/61/6klvksc4anxjzimwzaavdce1kvqd7rx.png", "df922cf878bfe7cafb991a1473e3b867574620e13ec56629c8b50fe5ca0d932e", 777454, 453181),
                new PortraitPicture("UT_Hero_Card2_121_01_sfw", "6/60/88o6j2y6c8iv4hnf8tgwt19z3js4vwt.png", "bceb8e7609c57369dc3e17ae5e7044e527b216dd1817c411a254667b8fe6b379", 344777, 188991),
            } },
        },
        new[]
        {
            new PortraitEdition("2025-06", "") { Pictures = new[]
            {
                new PortraitPicture("UT_Hero_Card_123_sfw", "archive/f/f0/20260913105224%21UT_Hero_Card_123_sfw.png", "f82bb462e6b664faeb227721ef1ca7d92ef684db75fd290da11a495e84d506cc", 966680),
                new PortraitPicture("UT_Hero_Card2_123_sfw", "archive/0/02/20260512061846%21UT_Hero_Card2_123_sfw.png", "2b4f1cfd0fa2da8ea8d8a71d261a21e3e1a5a8dbbea02183a530bc7229a30853", 339727),
                new PortraitPicture("UT_Hero_RolePhoto_123_sfw", "6/63/hpuu09df8lr79aihteg94bfjzfbgmv9.png", "dffca5aabef3cb971ef261dd6d5506e9903c42363003ffa2c4bcd06647f9ba09", 106169),
            } },
            new PortraitEdition("3.1 版本", "游戏 3.1 版本时在用") { Pictures = new[]
            {
                new PortraitPicture("UT_Hero_Card_123_sfw", "archive/f/f0/20261013090651%21UT_Hero_Card_123_sfw.png", "e1cf0bcd5ab98fb48f4b733e1ba0615860a6215e5d35829cf2f2eb272d0d05b6", 955173),
                new PortraitPicture("UT_Hero_Card2_123_sfw", "0/02/tla6r9u8w9a6wiww70a9x33wowwx91i.png", "126110b3bff96b140d4154496492a70337e1a06cf16e439955d8621957838caa", 331219),
            } },
            new PortraitEdition("2026-09", "") { Now = true, Pictures = new[]
            {
                new PortraitPicture("UT_Hero_Card_123_sfw", "archive/f/f0/20261013090450%21UT_Hero_Card_123_sfw.png", "a0ae8f0d1fe27a312b00d22aaf913c1d00f4427574c885eb8852c87f56fa6e2e", 859256, 513281),
            } },
        },
        new[]
        {
            new PortraitEdition("3.1 版本", "游戏 3.1 版本时在用") { Pictures = new[]
            {
                new PortraitPicture("UT_Hero_Card_123_01_sfw", "archive/f/fd/20261013090650%21UT_Hero_Card_123_01_sfw.png", "7149a8d29b286df2725459ec1515ea03da691d7934adea11a7a36fb1874d3724", 962030),
                new PortraitPicture("UT_Hero_Card2_123_01_sfw", "3/3d/13qyocza2x63mqv32eveg45fprgp7lm.png", "182d6ac72f39ede9f204713f2cb587f6b788f7c8e5af0d088f4ae310bd2c411c", 334970),
            } },
            new PortraitEdition("2026-09", "") { Now = true, Pictures = new[]
            {
                new PortraitPicture("UT_Hero_Card_123_01_sfw", "archive/f/fd/20261013090449%21UT_Hero_Card_123_01_sfw.png", "21fa8aa8022c1720cd858e3816c71049437b9619c14216df8f90020d777470e5", 874874, 479837),
            } },
        },
        new[]
        {
            new PortraitEdition("2026-04", "") { Pictures = new[]
            {
                new PortraitPicture("UT_Hero_Card_128_sfw", "archive/a/ad/20261013090348%21UT_Hero_Card_128_sfw.png", "bbf1ed4a1bf63ac9f4a3174529d463133ee1dd0103473e8a425dbfa2fd6c9273", 640418),
                new PortraitPicture("UT_Hero_Card2_128_sfw", "5/58/s90m5s7rebopy3nxumb3tt7lvix661k.png", "16a8504150787aece9d383ca0afa97292ac8dfc76e4a3df23fbdd24be323c890", 294608),
                new PortraitPicture("UT_Hero_RolePhoto_128_sfw", "archive/5/5d/20260731071518%21UT_Hero_RolePhoto_128_sfw.png", "ee114596cd346455c7a758ffc1f06de4f84d3bbd03708536c0a4812a9758702c", 95614),
            } },
            new PortraitEdition("2026-10", "") { Now = true, Pictures = new[]
            {
                new PortraitPicture("UT_Hero_Card_128_sfw", "a/ad/4tyaypkn4fcv6gmr2vpuug5xqmhtjyx.png", "7889c938ca11ca85d2f2494c69faefd6ae3e1cb487c2d28e4b72e94b596eed9b", 665844, 361020),
                new PortraitPicture("UT_Hero_RolePhoto_128_sfw", "5/5d/kolbpqvywdzmlid7wpi0ng598gge0pk.png", "754ff7c166e85dd71643a24fd60af1b9c9a98226e882e81bfe37e8866c76806b", 100322, 50661),
            } },
        },
        new[]
        {
            new PortraitEdition("2026-07", "游戏 3.2 版本早期在用，只有应战时不同") { Pictures = new[]
            {
                new PortraitPicture("UT_Hero_Bust_128_01_0_sfw", "archive/a/a8/20261015041119%21UT_Hero_Bust_128_01_0_sfw.png", "80368f6202891b32a0d6e3d1fe66cba389914d25d1c60ea3eb9c5be9546a6cce", 453338),
            } },
            new PortraitEdition("2026-10", "只有应战时不同") { Now = true, Pictures = new[]
            {
                new PortraitPicture("UT_Hero_Bust_128_01_0_sfw", "a/a8/4tcb1wbxhw58owuq9lfx69gbpgswdvr.png", "e8acfd486a9ded1675fe81cf0db9382c724eb3922bcc9e8e421caa80425fb22a", 414476, 208807),
            } },
        },
        new[]
        {
            new PortraitEdition("2024-06", "") { Scale = 1.152f, X = 4f, Y = -4f, Wide = 1261, High = 1071, Pictures = new[]
            {
                new PortraitPicture("UT_Hero_Card_101", "archive/2/26/20260123074945%21UT_Hero_Card_101.png", "b27df26a6fb5bc0b01daefaa441af2b8ba925b5ef0d001f49df1bb3c60b20273", 737231),
            } },
            new PortraitEdition("2026-01", "") { Now = true, Pictures = new[]
            {
                new PortraitPicture("UT_Hero_Card_101", "2/26/khu84xjdi8lc4w7coj0d38mb92uxcjh.png", "a25c2a6ee0e3eafd1c7b37d4bdaa8b3fa95b6219e3d0ddcd79bb7ddd8ded865d", 886002, 491009),
            } },
        },
        new[]
        {
            new PortraitEdition("2024-06", "") { Scale = 1.112f, X = 40f, Y = -32f, Wide = 800, High = 1096, Pictures = new[]
            {
                new PortraitPicture("UT_Hero_Card_102", "archive/8/84/20260123074945%21UT_Hero_Card_102.png", "16f881efe5366043a198b1ba055b216344aac25c712a60c4bb39e4975e24caaf", 497794),
            } },
            new PortraitEdition("2026-01", "") { Now = true, Pictures = new[]
            {
                new PortraitPicture("UT_Hero_Card_102", "8/84/kxxa5zr3gemnxp7b6rfgfbtzw3o2gai.png", "2920fedc2d1632a77cdaf809b2d8123a7483bb3ca7713546c3a9cf12033ebe8b", 785229, 430546),
            } },
        },
        new[]
        {
            new PortraitEdition("2024-06", "") { Scale = 1.024f, X = -24f, Y = -44f, Wide = 1056, High = 1280, Pictures = new[]
            {
                new PortraitPicture("UT_Hero_Card_103", "archive/f/fc/20260123074945%21UT_Hero_Card_103.png", "31a33f64063949ed42693b74c4267a9f3f71fca15e775f3c22122b2cbe71e987", 740334),
            } },
            new PortraitEdition("2026-01", "") { Now = true, Pictures = new[]
            {
                new PortraitPicture("UT_Hero_Card_103", "f/fc/2zdwonanfkho26fbeamkxj7rn85vuf0.png", "6a72d9b66aa5b19d94fa46663cf4703dd6f4c5d4a22eeaf162b5714de324f844", 678759, 375031),
            } },
        },
        new[]
        {
            new PortraitEdition("2024-06", "") { Scale = 1f, X = -20f, Y = -24f, Wide = 1200, High = 1340, Pictures = new[]
            {
                new PortraitPicture("UT_Hero_Card_104", "archive/e/e7/20260123074945%21UT_Hero_Card_104.png", "5fd17bffef9406ea494d39e6696e9f218051b18fba89ccaef5455f871b66f408", 722151),
            } },
            new PortraitEdition("2026-01", "") { Now = true, Pictures = new[]
            {
                new PortraitPicture("UT_Hero_Card_104", "e/e7/piqzoyg84b8roy7sr9i9gwk4kul9mfw.png", "f3da061b89450f6e9e15c8a19104f09fb090ce2540252a3132d8c3d9f129737f", 809177, 428599),
            } },
        },
        new[]
        {
            new PortraitEdition("2024-06", "") { Scale = 0.844f, X = 88f, Y = -8f, Wide = 808, High = 1200, Pictures = new[]
            {
                new PortraitPicture("UT_Hero_Card_106", "archive/b/bb/20261013090401%21UT_Hero_Card_106.png", "4187897b24902ab6a9332537fcbd35e7dc0ad2debaff41ff402fff6122122534", 681380),
                new PortraitPicture("UT_Hero_Card2_106", "7/74/sgq7w06xgwau3smc3lxorsnhgmz9e77.png", "02c03de2da0cf1f29222360a19ecce70b76d17a6ecbe5f10a9f9a2b664665860", 314497),
            } },
            new PortraitEdition("2026-11", "") { Now = true, Pictures = new[]
            {
                new PortraitPicture("UT_Hero_Card_106", "b/bb/ibzqtcb3ervf1p58tm8p5nr8oms06j2.png", "8ed7b7cf9e7cbd29e07d2ed08f6c5efb28d828f4559edb92caf790e78bbb9201", 784939, 393265),
            } },
        },
        new[]
        {
            new PortraitEdition("2024-06", "") { Scale = 0.88f, X = -20f, Y = -12f, Wide = 940, High = 1200, Pictures = new[]
            {
                new PortraitPicture("UT_Hero_Card_107", "archive/5/5a/20260123074946%21UT_Hero_Card_107.png", "f8d94679e5371284b4a3844d7f7479e77933f9c72305eaf9363c3d65fee1bbee", 498575),
            } },
            new PortraitEdition("2026-01", "") { Now = true, Pictures = new[]
            {
                new PortraitPicture("UT_Hero_Card_107", "5/5a/7z3mgiz9wi5hvzwnq7vm7jgnpjnmts5.png", "858688da06c54753bc035fb44b9112b1abc91250acc254abf7f8b10ddf745ea4", 538542, 299247),
            } },
        },
        new[]
        {
            new PortraitEdition("2024-06", "") { Scale = 1.028f, X = -24f, Y = -16f, Wide = 900, High = 1332, Pictures = new[]
            {
                new PortraitPicture("UT_Hero_Card_108", "archive/e/e3/20260123074946%21UT_Hero_Card_108.png", "ab6fe197ab9ec05f54d952e44a9e732b583559919c851c3d1336bee8b5265530", 781788),
                new PortraitPicture("UT_Hero_Card2_108", "archive/b/ba/20260512061749%21UT_Hero_Card2_108.png", "3fbfeacc143cc3a96866e08ff3b80c1095ac94fc97da0876740d872623072a41", 314185),
                new PortraitPicture("UT_Hero_RolePhoto_108", "9/92/bicolawu44dqputgyhz9nrv3didxdfu.png", "e71bb6be14231a7ab9e15dbc841ef01875211f67b9b65906424d276d2d00ebfa", 98338),
                new PortraitPicture("UT_Hero_ThinCard_108", "7/75/2jwj4ee68qzcaqqbsbnsd7uwvvskozt.png", "16e09e6b8f4215520908ba19ccaa9f1bae156b82ed90d0f27181787365b73efa", 65951),
            } },
            new PortraitEdition("2026-01", "") { Now = true, Pictures = new[]
            {
                new PortraitPicture("UT_Hero_Card_108", "e/e3/4jtjlulgf3ldsrvrqmrohxalt7tqipm.png", "3c829274f0ccef6ca22ffca5b2537a0bf2240103ac6616a4a4311a073257dca6", 806402, 451996),
                new PortraitPicture("UT_Hero_Card2_108", "b/ba/65wi8cmna1qn0akq98x3wvhdc2mmgmq.png", "0fa79910359a0184dafd5aef603272d65379e6d8b41b9fa270ab1b04c110c746", 305628, 160764),
            } },
        },
        new[]
        {
            new PortraitEdition("2024-06", "") { Like = "UT_Hero_Card_109_Max", Pictures = new[]
            {
                new PortraitPicture("UT_Hero_Card_109_Max_2", "5/5b/s6pjqlgmpxe2jmu7zx2ycuw9j3g1and.png", "4659ff770f288888d62901d8f74e69cb5c2e643130d00427c398148b2268278b", 910450, wiki: "UT_Hero_Card_109_Max"),
                new PortraitPicture("UT_Hero_Card2_109_Max_2", "e/e9/qkm1dvzgqx1c1ehx7qle4dzxyj8oi0i.png", "13d8b60045fde82c251c2f655646c3c581f5c4f8cb4a706b585573b9098b3608", 255251, wiki: "UT_Hero_Card2_109_Max"),
                new PortraitPicture("UT_Hero_ThinCard_109_Max_2", "4/43/bp193wqz1sjjszjrxg2hyrza8meej05.png", "0a3772b5e4c1f358c644a9d83b4028ef2427328ab19c4f33d40be48f2e062ca6", 48438, wiki: "UT_Hero_ThinCard_109_Max"),
            } },
            new PortraitEdition("2024-06", "") { Now = true, Pictures = new[]
            {
                new PortraitPicture("UT_Hero_Card_109_Max_2", "6/60/1gadrmxb33joazddkewh9vldllagiz4.png", "9362e2488da69a5d63cf2a9182dba5b654a1de6e28a679d60b1e8c24b437ff65", 1104756, 639550),
                new PortraitPicture("UT_Hero_Card2_109_Max_2", "7/7f/br6jn1lx2wv6cjw73y7luqoviufs1sy.png", "bf65b41e3a92fea4f0f3ad68f5d69df8a708cffb656de36ad0823d494c4862b3", 297009, 173732),
                new PortraitPicture("UT_Hero_ThinCard_109_Max_2", "4/43/qs5e3dh8c54bp9o47kcdaej7jl9l6kj.png", "fed7374dabbd0d705596eda21f228457e6e37b1ef857939cf7d3507962481184", 62071, 34782),
            } },
        },
        new[]
        {
            new PortraitEdition("2024-06", "") { Scale = 1f, X = 68f, Y = 0f, Wide = 1040, High = 1280, Pictures = new[]
            {
                new PortraitPicture("UT_Hero_Card_110", "archive/b/bd/20261112152113%21UT_Hero_Card_110.png", "60aff6a7e25ef67a3d91b10de7c3d44a0423026795eda5a16acdf20c338c5b02", 760972),
            } },
            new PortraitEdition("2026-11", "") { Now = true, Pictures = new[]
            {
                new PortraitPicture("UT_Hero_Card_110", "b/bd/ael6ol1e1qmw3sbxz5fwyf1eyiy1sdx.png", "176c9b7249cc590f60d95b71dd888166cfb7850289d27081d08309a55da3f70c", 737349, 818658),
            } },
        },
        new[]
        {
            new PortraitEdition("2024-06", "") { Scale = 1.004f, X = 12f, Y = -28f, Wide = 880, High = 1200, Pictures = new[]
            {
                new PortraitPicture("UT_Hero_Card_113", "archive/0/0e/20260123074946%21UT_Hero_Card_113.png", "de54892853fa027170a3b2781241c7f6d9ebfa546929ff42277e9ee1b7f0c51c", 498445),
                new PortraitPicture("UT_Hero_Card2_113", "archive/5/51/20260512062034%21UT_Hero_Card2_113.png", "f8ea9fba35b3b3a3774a68b9ff9dd6bc3a031c6463f46d4c10116f6794f2fbf2", 267820),
            } },
            new PortraitEdition("2026-01", "") { Now = true, Pictures = new[]
            {
                new PortraitPicture("UT_Hero_Card_113", "0/0e/hj0osll523556i36inlgqx6laz5dia6.png", "cb649439afd69f03962f701fd176447cd4cbb0632ea69ba4d4069fcdb7286acb", 555613, 331341),
                new PortraitPicture("UT_Hero_Card2_113", "5/51/n5j18ljh8ee2bk3wr0cm9p0cfdwq3xh.png", "9a95f78ae3af0b0a058594d9db0095a73e5ccfc9e699c7271b00306d6fc3e57a", 262036, 155878),
            } },
        },
        new[]
        {
            new PortraitEdition("2024-06", "") { Scale = 1f, X = -8f, Y = -36f, Wide = 1140, High = 1120, Pictures = new[]
            {
                new PortraitPicture("UT_Hero_Card_114", "archive/e/ec/20260123074946%21UT_Hero_Card_114.png", "7b42f0219304837e485f58319cb61f8047c556bff040de834611e313dac0d80f", 943099),
            } },
            new PortraitEdition("2026-01", "") { Now = true, Pictures = new[]
            {
                new PortraitPicture("UT_Hero_Card_114", "e/ec/s624smrtxbjdg9j23jjqsrxquojaknm.png", "f21693355b212d757151a976075f7abcedcde44eb46dd8802bf3da4cd2fb7faf", 1043308, 633053),
            } },
        },
        new[]
        {
            new PortraitEdition("2024-06", "") { Scale = 0.94f, X = 8f, Y = -24f, Wide = 1140, High = 1200, Pictures = new[]
            {
                new PortraitPicture("UT_Hero_Card_115", "archive/f/f7/20260123074946%21UT_Hero_Card_115.png", "7114caeacc15ffb7f78330d4eeae7da826f99ce78011a278a7470dac2f6ac453", 802773),
            } },
            new PortraitEdition("2026-01", "") { Now = true, Pictures = new[]
            {
                new PortraitPicture("UT_Hero_Card_115", "f/f7/dy1b4dsqbi7ijqoa6u2vwnt68ix1z4p.png", "5a1c374a14765c7e4e0ce9167387469213af3ef1c84ed514a884f870d15b3437", 892779, 501525),
            } },
        },
        new[]
        {
            new PortraitEdition("早期", "2026-10 传到 bwiki，推测是更早的图") { Scale = 1.004f, X = -4f, Y = -12f, Wide = 1660, High = 1904, Pictures = new[]
            {
                new PortraitPicture("UT_Hero_Card_121_03", "archive/5/57/20261015040451%21UT_Hero_Card_121_03.png", "1d304d0a02ffe3add64a6db69e7def84f75a3168dc236343bc3d5981bd852607", 1581228),
            } },
            new PortraitEdition("2026-06", "") { Now = true, Pictures = new[]
            {
                new PortraitPicture("UT_Hero_Card_121_03", "archive/5/57/20261013090445%21UT_Hero_Card_121_03.png", "d0cd8d2ba3f87009c09dcda383f4efdceffca01eeb6ffe0fe30d8e3b9da8b613", 1598926, 963932),
            } },
        },
        new[]
        {
            new PortraitEdition("2026-02", "") { Scale = 1.024f, X = 0f, Y = 0f, Wide = 1408, High = 1884, Pictures = new[]
            {
                new PortraitPicture("UT_Hero_Card_123_02", "archive/e/e9/20260205165704%21UT_Hero_Card_123_02.png", "2f5915093aaa0ce195606117469d0ee8907f424372b159525ec78374bfe72615", 1753732),
                new PortraitPicture("UT_Hero_Card2_123_02", "archive/1/14/20260512062217%21UT_Hero_Card2_123_02.png", "86bc394929c9e37b58a1e3c38f5b44f9bb6ea4984c580f629c5c59bd588e38d3", 390461),
                new PortraitPicture("UT_Hero_RolePhoto_123_02", "8/81/inkm1wtq5wqhcyw21cnujgg15zeo5fi.png", "107bd0ff9c0cf33246fdbe0dd45eff398174960765b03148c9a4381601d46d2f", 119923),
            } },
            new PortraitEdition("2026-02", "") { Now = true, Pictures = new[]
            {
                new PortraitPicture("UT_Hero_Card_123_02", "e/e9/64c3mvx1psvem0gb2su5q2j1xkf34zv.png", "15f8ad4e06e8c84330c80d988b2e1dda54b9c5da85fa7e6ef684f071b3f39585", 1816102, 1056255),
                new PortraitPicture("UT_Hero_Card2_123_02", "1/14/2ogcdimv7tshd26skl1z35awx61fkn7.png", "fc5be1d2d44c681d6822dea90e186860f250e5ede560884a11dea3187b80b53b", 384660, 216758),
            } },
        },
    };
}
