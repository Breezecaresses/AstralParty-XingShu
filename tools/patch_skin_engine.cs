using System;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;
using Mono.Cecil.Rocks;

/// <summary>
/// Surgical, idempotent Mono.Cecil patcher wiring the 4 XingShu Fine Skin Runtime hooks into
/// AstralParty.Runtime.dll (identical on Windows 4 channels and Android IL2CPP):
/// 1. Core.AudioManager::SendEvent (3 overloads) -> XingShuSkinRuntime::TryInterceptAudioEvent
/// 2. Core.Unit.BattleActor::get_DirectorPlaying -> XingShuSkinRuntime::ShouldHoldBattleActor
/// 3. UI.FightWindow::ShowFightVideo             -> XingShuSkinRuntime::TryInterceptFightVideo
/// 4. Core.CharacterAssetManager::GetTexture     -> XingShuSkinRuntime::TryResolveWorldTexture
/// </summary>
class SkinEnginePatcher
{
    static void Main(string[] args)
    {
        try
        {
            Patch(args);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex.GetType().FullName + ": " + ex.Message);
            Console.Error.WriteLine(ex.StackTrace);
            Environment.Exit(1);
        }
    }

    static void Patch(string[] args)
    {
        if (args.Length < 4)
        {
            throw new ArgumentException("Usage: SkinEnginePatcher <inputDll> <hooksDll> <outputDll> <repoRoot>");
        }

        string inputDll = Path.GetFullPath(args[0]);
        string hooksDll = Path.GetFullPath(args[1]);
        string outputDll = Path.GetFullPath(args[2]);
        string repoRoot = Path.GetFullPath(args[3]);

        var resolver = new DefaultAssemblyResolver();
        resolver.AddSearchDirectory(Path.GetDirectoryName(inputDll));
        resolver.AddSearchDirectory(Path.GetDirectoryName(hooksDll));
        foreach (string dir in new[] { "updated_20261019_verified", "unity", "framework", "thirdparty", "../build/bin/Release" })
        {
            string full = Path.GetFullPath(Path.Combine(repoRoot, "XingShu-Dev", "references", dir));
            if (Directory.Exists(full)) resolver.AddSearchDirectory(full);
        }

        var readerParams = new ReaderParameters { AssemblyResolver = resolver };
        using (var game = AssemblyDefinition.ReadAssembly(inputDll, readerParams))
        using (var hooks = AssemblyDefinition.ReadAssembly(hooksDll, readerParams))
        {
            var module = game.MainModule;
            var skinType = hooks.MainModule.Types.Single(t => t.FullName == "XingShuRuntime.SkinEngine.XingShuSkinRuntime");
            var skinTypeRef = module.ImportReference(skinType);

            // Resolve Unity types from hooks/game references cleanly
            var audioHookDef = skinType.Methods.Single(m => m.Name == "TryInterceptAudioEvent" && m.Parameters.Count == 2);
            var worldTexHookDef = skinType.Methods.Single(m => m.Name == "TryResolveWorldTexture" && m.Parameters.Count == 1);

            var gameObjTypeRef = module.ImportReference(audioHookDef.Parameters[1].ParameterType);
            var textureTypeRef = module.ImportReference(worldTexHookDef.ReturnType);

            // 1. Core.AudioManager::SendEvent (all 3 overloads)
            var audioMgr = module.Types.Single(t => t.FullName == "Core.AudioManager");
            var sendEvents = audioMgr.Methods.Where(m => m.Name == "SendEvent" && m.HasBody && m.Parameters.Count >= 2
                && m.Parameters[0].ParameterType.FullName == "System.Int32").ToArray();
            if (sendEvents.Length != 3)
            {
                throw new InvalidOperationException("Expected 3 Core.AudioManager::SendEvent overloads, found " + sendEvents.Length);
            }

            var audioHookRef = new MethodReference("TryInterceptAudioEvent", module.TypeSystem.Boolean, skinTypeRef) { HasThis = false };
            audioHookRef.Parameters.Add(new ParameterDefinition(module.TypeSystem.Int32));
            audioHookRef.Parameters.Add(new ParameterDefinition(gameObjTypeRef));

            foreach (var m in sendEvents)
            {
                if (Calls(m, "XingShuSkinRuntime::TryInterceptAudioEvent")) continue;
                m.Body.SimplifyMacros();
                var il = m.Body.GetILProcessor();
                var first = m.Body.Instructions[0];
                il.InsertBefore(first, il.Create(OpCodes.Ldarg_1));
                il.InsertBefore(first, il.Create(OpCodes.Ldarg_2));
                il.InsertBefore(first, il.Create(OpCodes.Call, audioHookRef));
                il.InsertBefore(first, il.Create(OpCodes.Brfalse, first));
                il.InsertBefore(first, il.Create(OpCodes.Ldc_I4_0));
                il.InsertBefore(first, il.Create(OpCodes.Ret));
                m.Body.OptimizeMacros();
            }

            // 2. Core.Unit.BattleActor::get_DirectorPlaying
            var battleActorType = module.Types.Single(t => t.FullName == "Core.Unit.BattleActor");
            var dirPlaying = battleActorType.Methods.Single(m => m.Name == "get_DirectorPlaying" && m.HasBody && m.Parameters.Count == 0);
            var holdActorRef = new MethodReference("ShouldHoldBattleActor", module.TypeSystem.Boolean, skinTypeRef) { HasThis = false };
            holdActorRef.Parameters.Add(new ParameterDefinition(battleActorType));

            if (!Calls(dirPlaying, "XingShuSkinRuntime::ShouldHoldBattleActor"))
            {
                dirPlaying.Body.SimplifyMacros();
                var il = dirPlaying.Body.GetILProcessor();
                var first = dirPlaying.Body.Instructions[0];
                il.InsertBefore(first, il.Create(OpCodes.Ldarg_0));
                il.InsertBefore(first, il.Create(OpCodes.Call, holdActorRef));
                il.InsertBefore(first, il.Create(OpCodes.Brfalse, first));
                il.InsertBefore(first, il.Create(OpCodes.Ldc_I4_1));
                il.InsertBefore(first, il.Create(OpCodes.Ret));
                dirPlaying.Body.OptimizeMacros();
            }

            // 3. UI.FightWindow::ShowFightVideo(string)
            var fightWinType = module.Types.Single(t => t.FullName == "UI.FightWindow");
            var showFightVideo = fightWinType.Methods.Single(m => m.Name == "ShowFightVideo" && m.HasBody && m.Parameters.Count == 1);
            var fightVideoRef = new MethodReference("TryInterceptFightVideo", module.TypeSystem.Boolean, skinTypeRef) { HasThis = false };
            fightVideoRef.Parameters.Add(new ParameterDefinition(fightWinType));
            fightVideoRef.Parameters.Add(new ParameterDefinition(module.TypeSystem.String));

            if (!Calls(showFightVideo, "XingShuSkinRuntime::TryInterceptFightVideo"))
            {
                showFightVideo.Body.SimplifyMacros();
                var il = showFightVideo.Body.GetILProcessor();
                var first = showFightVideo.Body.Instructions[0];
                il.InsertBefore(first, il.Create(OpCodes.Ldarg_0));
                il.InsertBefore(first, il.Create(OpCodes.Ldarg_1));
                il.InsertBefore(first, il.Create(OpCodes.Call, fightVideoRef));
                il.InsertBefore(first, il.Create(OpCodes.Brfalse, first));
                il.InsertBefore(first, il.Create(OpCodes.Ret));
                showFightVideo.Body.OptimizeMacros();
            }

            // 4. Core.CharacterAssetManager::GetTexture(string)
            var assetMgrType = module.Types.Single(t => t.FullName == "Core.CharacterAssetManager");
            var getTexture = assetMgrType.Methods.Single(m => m.Name == "GetTexture" && m.HasBody && m.Parameters.Count == 1);
            var worldTexRef = new MethodReference("TryResolveWorldTexture", textureTypeRef, skinTypeRef) { HasThis = false };
            worldTexRef.Parameters.Add(new ParameterDefinition(module.TypeSystem.String));

            if (!Calls(getTexture, "XingShuSkinRuntime::TryResolveWorldTexture"))
            {
                getTexture.Body.SimplifyMacros();
                getTexture.Body.InitLocals = true;
                var tmp = new VariableDefinition(textureTypeRef);
                getTexture.Body.Variables.Add(tmp);

                var il = getTexture.Body.GetILProcessor();
                var first = getTexture.Body.Instructions[0];
                il.InsertBefore(first, il.Create(OpCodes.Ldarg_1));
                il.InsertBefore(first, il.Create(OpCodes.Call, worldTexRef));
                il.InsertBefore(first, il.Create(OpCodes.Stloc, tmp));
                il.InsertBefore(first, il.Create(OpCodes.Ldloc, tmp));
                il.InsertBefore(first, il.Create(OpCodes.Brfalse, first));
                il.InsertBefore(first, il.Create(OpCodes.Ldloc, tmp));
                il.InsertBefore(first, il.Create(OpCodes.Ret));
                getTexture.Body.OptimizeMacros();
            }

            // 5. UI.CriManaMovieControllerForGGraph::SetAsset(string, CriManaUsmAsset)
            var criCtrlType = module.Types.Single(t => t.FullName == "UI.CriManaMovieControllerForGGraph");
            var setAsset = criCtrlType.Methods.Single(m => m.Name == "SetAsset" && m.HasBody && m.Parameters.Count == 2);
            var criOverrideRef = new MethodReference("TryOverrideCriMovieAsset", module.TypeSystem.Boolean, skinTypeRef) { HasThis = false };
            criOverrideRef.Parameters.Add(new ParameterDefinition(module.TypeSystem.Object));
            criOverrideRef.Parameters.Add(new ParameterDefinition(module.TypeSystem.String));

            if (!Calls(setAsset, "XingShuSkinRuntime::TryOverrideCriMovieAsset"))
            {
                setAsset.Body.SimplifyMacros();
                var il = setAsset.Body.GetILProcessor();
                var first = setAsset.Body.Instructions[0];
                il.InsertBefore(first, il.Create(OpCodes.Ldarg_0));
                il.InsertBefore(first, il.Create(OpCodes.Ldarg_1));
                il.InsertBefore(first, il.Create(OpCodes.Call, criOverrideRef));
                il.InsertBefore(first, il.Create(OpCodes.Brfalse, first));
                il.InsertBefore(first, il.Create(OpCodes.Ret));
                setAsset.Body.OptimizeMacros();
            }

            // 6. Core.ExternalAssetManager/<PlayAnimationInUI>::MoveNext -> ObservePlayAnimationInUI
            //    Tags ExternalAnimationInstance(Clone) CharacterAnimator with standingPainting.ItemID + animeName
            //    so loading screen / room hero select preview chibis get hot-swapped too!
            var extMgrType = module.Types.Single(t => t.FullName == "Core.ExternalAssetManager");
            var playUiNested = extMgrType.NestedTypes.Single(t => t.Name.Contains("PlayAnimationInUI"));
            var playUiMoveNext = playUiNested.Methods.Single(m => m.Name == "MoveNext" && m.HasBody);
            var charAnimField = playUiNested.Fields.Single(f => f.FieldType.FullName == "Core.Unit.CharacterAnimator");
            var spField = playUiNested.Fields.Single(f => f.FieldType.FullName == "SkinStandingPaintingConfigureItem");
            var animeNameField = playUiNested.Fields.Single(f => f.Name == "animeName" && f.FieldType.FullName == "System.String");

            var obsUiRef = new MethodReference("ObservePlayAnimationInUI", module.TypeSystem.Void, skinTypeRef) { HasThis = false };
            obsUiRef.Parameters.Add(new ParameterDefinition(charAnimField.FieldType));
            obsUiRef.Parameters.Add(new ParameterDefinition(spField.FieldType));
            obsUiRef.Parameters.Add(new ParameterDefinition(module.TypeSystem.String));

            if (!Calls(playUiMoveNext, "XingShuSkinRuntime::ObservePlayAnimationInUI"))
            {
                playUiMoveNext.Body.SimplifyMacros();
                var il = playUiMoveNext.Body.GetILProcessor();
                var playClipCall = playUiMoveNext.Body.Instructions.Single(i =>
                    i.Operand is MethodReference mr && mr.Name == "PlayAnimationByPlayable");
                il.InsertAfter(playClipCall, il.Create(OpCodes.Call, obsUiRef));
                il.InsertAfter(playClipCall, il.Create(OpCodes.Ldfld, animeNameField));
                il.InsertAfter(playClipCall, il.Create(OpCodes.Ldarg_0));
                il.InsertAfter(playClipCall, il.Create(OpCodes.Ldfld, spField));
                il.InsertAfter(playClipCall, il.Create(OpCodes.Ldarg_0));
                il.InsertAfter(playClipCall, il.Create(OpCodes.Ldfld, charAnimField));
                il.InsertAfter(playClipCall, il.Create(OpCodes.Ldarg_0));
                playUiMoveNext.Body.OptimizeMacros();
            }

            game.Write(outputDll);
        }

        // Post-write verification
        using (var verified = AssemblyDefinition.ReadAssembly(outputDll, readerParams))
        {
            var vm = verified.MainModule;
            int audioPatched = vm.Types.Single(t => t.FullName == "Core.AudioManager")
                .Methods.Count(m => m.Name == "SendEvent" && m.HasBody && Calls(m, "XingShuSkinRuntime::TryInterceptAudioEvent"));
            bool actorPatched = Calls(vm.Types.Single(t => t.FullName == "Core.Unit.BattleActor").Methods.Single(m => m.Name == "get_DirectorPlaying"), "XingShuSkinRuntime::ShouldHoldBattleActor");
            bool videoPatched = Calls(vm.Types.Single(t => t.FullName == "UI.FightWindow").Methods.Single(m => m.Name == "ShowFightVideo"), "XingShuSkinRuntime::TryInterceptFightVideo");
            bool texPatched = Calls(vm.Types.Single(t => t.FullName == "Core.CharacterAssetManager").Methods.Single(m => m.Name == "GetTexture"), "XingShuSkinRuntime::TryResolveWorldTexture");
            bool criPatched = Calls(vm.Types.Single(t => t.FullName == "UI.CriManaMovieControllerForGGraph").Methods.Single(m => m.Name == "SetAsset"), "XingShuSkinRuntime::TryOverrideCriMovieAsset");
            bool extUiPatched = Calls(vm.Types.Single(t => t.FullName == "Core.ExternalAssetManager").NestedTypes.Single(t => t.Name.Contains("PlayAnimationInUI")).Methods.Single(m => m.Name == "MoveNext"), "XingShuSkinRuntime::ObservePlayAnimationInUI");

            if (audioPatched != 3 || !actorPatched || !videoPatched || !texPatched || !criPatched || !extUiPatched)
            {
                throw new InvalidOperationException($"Verification failed: audio={audioPatched}/3, actor={actorPatched}, video={videoPatched}, worldTex={texPatched}, criUsm={criPatched}, extUi={extUiPatched}");
            }

            if (vm.GetTypeReferences().Any(tr =>
                (tr.FullName == "Core.Unit.BattleActor" || tr.FullName == "UI.FightWindow" || tr.FullName == "UI.CriManaMovieControllerForGGraph" || tr.FullName == "Core.Unit.CharacterAnimator")
                && string.Equals(tr.Scope.Name, "AstralParty.Runtime", StringComparison.OrdinalIgnoreCase)))
            {
                throw new InvalidOperationException("Verified output DLL introduced self-referencing external TypeReference");
            }
        }

        Console.WriteLine("PASS: SkinEngine hooks patched & verified (AudioManager x3, BattleActor, FightWindow, CharacterAssetManager, CriMovieController, ExternalAssetManager)");
    }

    static bool Calls(MethodDefinition method, string needle)
    {
        return method != null && method.HasBody && method.Body.Instructions.Any(i =>
            i.Operand is MethodReference mr && mr.FullName.Contains(needle));
    }
}
