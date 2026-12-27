// Compiled with the actual installer for a staging check. Never load an inspected assembly.
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using XingShuRuntime.Engine;

internal static class Inspect
{
    // Inspect only public identities. No assembly loading or execution.
    static void CheckUnity(string[] args)
    {
        bool output = args[0] == "ui-contracts";
        var names = output ? args.Skip(1).Select(p => Path.GetFileNameWithoutExtension(p)).ToArray()
                           : args.Skip(3).ToArray();
        if (names.Length == 0 || names.Distinct().Count() != names.Length ||
            names.Any(n => !n.StartsWith("UnityEngine.", StringComparison.Ordinal)))
            throw new Exception("Unity 编译声明清单异常。");
        int count = output ? names.Length : 2;
        for (int i = 0; i < count; i++)
        {
            using var pe = new PEReader(File.OpenRead(args[i + 1]));
            var md = pe.GetMetadataReader();
            if (output)
            {
                var def = md.GetAssemblyDefinition();
                if (md.GetString(def.Name) != names[i] || def.Version != Expected(names[i]) ||
                    md.GetString(def.Culture).Length != 0 || md.GetBlobBytes(def.PublicKey).Length != 0)
                    throw new Exception($"Unity 编译声明与预期不符 {names[i]}");
                continue;
            }
            foreach (var name in names)
            {
                var refs = md.AssemblyReferences.Select(md.GetAssemblyReference)
                    .Where(r => md.GetString(r.Name) == name).ToArray();
                bool hostOnly = name is "UnityEngine.ImageConversionModule" or "UnityEngine.VideoModule"
                    or "UnityEngine.AndroidJNIModule";
                bool gameOnly = name is "UnityEngine.PhysicsModule" or "UnityEngine.ScreenCaptureModule"
                    or "UnityEngine.TextCoreFontEngineModule" or "UnityEngine.UnityWebRequestTextureModule"
                    or "UnityEngine.AudioModule";
                if (name == "UnityEngine.Physics2DModule")
                {
                    // The SDK has already checked these two inputs against the selected catalog.
                    using var owner = new PEReader(File.OpenRead(Path.Combine(Path.GetDirectoryName(args[1]),
                        i == 0 ? "Cinemachine.dll" : "UniTask.dll")));
                    var source = owner.GetMetadataReader();
                    var targets = source.AssemblyReferences.Select(source.GetAssemblyReference)
                        .Where(r => source.GetString(r.Name) == name).ToArray();
                    if (targets.Length != 1 || targets[0].Version != Expected(name) ||
                        source.GetString(targets[0].Culture).Length != 0 ||
                        source.GetBlobBytes(targets[0].PublicKeyOrToken).Length != 0)
                        throw new Exception("当前安装的 Physics2D 引用不匹配。");
                    if (refs.Length == 0) continue;
                }
                if (refs.Length == 0 && ((i == 1 && hostOnly) || (i == 0 && gameOnly))) continue;
                if (refs.Length != 1 || refs[0].Version != Expected(name) || md.GetString(refs[0].Culture).Length != 0 ||
                    md.GetBlobBytes(refs[0].PublicKeyOrToken).Length != 0)
                    throw new Exception($"游戏与宿主的 {name} 引用不匹配，请提供完整的同版引用。");
            }
        }

        static Version Expected(string name) => new Version(name == "UnityEngine.UI" ? 1 : 0, 0, 0, 0);
    }

    static void CheckPlayerIdentity(MetadataReader owner, AssemblyName module)
    {
        foreach (var handle in owner.AssemblyReferences)
        {
            var reference = owner.GetAssemblyReference(handle);
            if (owner.GetString(reference.Name) != module.Name) continue;
            var expected = reference.GetAssemblyName();
            if (expected.Version != module.Version ||
                !string.Equals(expected.CultureName ?? "", module.CultureName ?? "", StringComparison.OrdinalIgnoreCase) ||
                !(expected.GetPublicKeyToken() ?? Array.Empty<byte>()).SequenceEqual(module.GetPublicKeyToken() ?? Array.Empty<byte>()))
                throw new Exception($"游戏或宿主与 {module.Name} 的版本或签名不符。请核对引用来源。");
        }
    }

    static int Main(string[] args)
    {
        try
        {
            if (args[0] == "ui" || args[0] == "ui-contracts")
            {
                CheckUnity(args);
                return 0;
            }
            if (args[0] == "refs")
            {
                using var pe = new PEReader(File.OpenRead(args[1]));
                var m = pe.GetMetadataReader();
                var engines = m.TypeDefinitions.Select(m.GetTypeDefinition).Where(t =>
                    m.GetString(t.Namespace) == "XingShuRuntime.Engine" && m.GetString(t.Name) == "XingShuPluginEngine").ToArray();
                if (m.GetString(m.GetAssemblyDefinition().Name) != "XingShu.Runtime" || engines.Length != 1)
                    throw new Exception("需要真实的 XingShu.Runtime.dll。不能使用模拟宿主。");
                var engine = engines[0];
                using var core = new PEReader(File.OpenRead(args[2]));
                var coreMeta = core.GetMetadataReader();
                if (coreMeta.GetString(coreMeta.GetAssemblyDefinition().Name) != "mscorlib")
                    throw new Exception("mscorlib.dll 内容不匹配。");
                var field = engine.GetFields().Select(m.GetFieldDefinition)
                    .Single(f => m.GetString(f.Name) == "ApiVersion");
                int version = m.GetBlobReader(m.GetConstant(field.GetDefaultValue()).Value).ReadInt32();
                if (version != 1) throw new Exception($"引用提供 API {version}，请使用匹配的 SDK。");
                var gamePath = args.Skip(3).SingleOrDefault(p => Path.GetFileName(p) == "AstralParty.Runtime.dll");
                using var game = gamePath == null ? null : new PEReader(File.OpenRead(gamePath));
                var gameMeta = game?.GetMetadataReader();
                foreach (string path in args.Skip(3))
                {
                    using var module = new PEReader(File.OpenRead(path));
                    var metadata = module.GetMetadataReader();
                    if (!metadata.IsAssembly || metadata.GetString(metadata.GetAssemblyDefinition().Name)
                        != Path.GetFileNameWithoutExtension(path))
                        throw new Exception($"引用文件与程序集名称不符 {Path.GetFileName(path)}");
                    string name = metadata.GetString(metadata.GetAssemblyDefinition().Name);
                    if (name.StartsWith("UnityEngine.", StringComparison.Ordinal))
                    {
                        var definition = metadata.GetAssemblyDefinition().GetAssemblyName();
                        CheckPlayerIdentity(m, definition);
                        if (gameMeta != null) CheckPlayerIdentity(gameMeta, definition);
                    }
                }
                return 0;
            }

            var bytes = File.ReadAllBytes(args[1]);
            using var reader = new PEReader(new MemoryStream(bytes));
            if (!reader.PEHeaders.IsDll)
                throw new Exception("入口文件不是有效的 DLL 程序集（缺少 IMAGE_FILE_DLL 标记）。");
            var md = reader.GetMetadataReader();
            if (md.GetString(md.GetAssemblyDefinition().Name) != args[2]
                || XingShuPluginMetadata.TryReadPeAssemblySimpleName(bytes) != args[2])
                throw new Exception("DLL 的程序集名称与清单不一致。");
            var references = md.AssemblyReferences.Select(r => md.GetString(md.GetAssemblyReference(r).Name)).ToArray();
            if (!references.Contains("XingShu.Runtime") || !references.Contains("mscorlib")
                || references.Contains("Sdk.Placeholders"))
                throw new Exception("入口须引用真实的星枢与游戏框架，不能发布离线测试产物。");
            var entryBase = md.TypeDefinitions.Single(h =>
            {
                var t = md.GetTypeDefinition(h);
                return md.GetString(t.Name) == "PluginBase" && t.Namespace.IsNil;
            });
            // Count indirect subclasses and other plugin implementations too. The game scans
            // all concrete implementations, so merely finding one direct subclass isn't enough.
            bool ImplementsPlugin(TypeDefinition t)
            {
                var parents = new System.Collections.Generic.HashSet<EntityHandle>();
                while (true)
                {
                    foreach (var h in t.GetInterfaceImplementations())
                    {
                        var iface = md.GetInterfaceImplementation(h).Interface;
                        if (iface.Kind != HandleKind.TypeReference) continue;
                        var type = md.GetTypeReference((TypeReferenceHandle)iface);
                        if (md.GetString(type.Namespace) == "XingShuRuntime.Engine" &&
                            md.GetString(type.Name) == "IXingShuPlugin") return true;
                    }
                    EntityHandle parent = t.BaseType;
                    if (parent.Kind == HandleKind.TypeSpecification)
                    {
                        var spec = md.GetTypeSpecification((TypeSpecificationHandle)parent);
                        var blob = md.GetBlobReader(spec.Signature);
                        if (blob.ReadSignatureTypeCode() != SignatureTypeCode.GenericTypeInstance ||
                            blob.ReadSignatureTypeCode() != SignatureTypeCode.TypeHandle)
                            throw new BadImageFormatException("不支持的泛型基类签名。");
                        parent = blob.ReadTypeHandle();
                    }
                    if (parent.Kind != HandleKind.TypeDefinition || parent.IsNil) return false;
                    if (!parents.Add(parent)) throw new BadImageFormatException();
                    t = md.GetTypeDefinition((TypeDefinitionHandle)parent);
                }
            }
            var entries = md.TypeDefinitions.Select(md.GetTypeDefinition)
                .Where(t => (t.Attributes & TypeAttributes.Abstract) == 0 && ImplementsPlugin(t)).ToArray();
            if (entries.Length != 1 || (entries[0].Attributes & TypeAttributes.VisibilityMask) != TypeAttributes.Public
                || entries[0].BaseType != (EntityHandle)entryBase || entries[0].GetGenericParameters().Count != 0
                || !entries[0].GetMethods().Select(md.GetMethodDefinition).Any(method =>
                {
                    if (md.GetString(method.Name) != ".ctor" ||
                        (method.Attributes & MethodAttributes.MemberAccessMask) != MethodAttributes.Public) return false;
                    var signature = md.GetBlobReader(method.Signature);
                    signature.ReadSignatureHeader();
                    return signature.ReadCompressedInteger() == 0;
                }))
                throw new Exception("请只保留一个 public、非抽象、有公开无参构造函数的 PluginBase 直接子类。");

            if (args[0] == "stage")
            {
                string dll = XingShuPluginHotUpdaterCore.ExtractAndStagePluginZip(
                    args[4], File.ReadAllBytes(args[3]), args[5], args[6], args[7], args[8], out var dir);
                var installed = XingShuPluginMetadata.TryReadSidecar(dir);
                if (Path.GetFileName(dir) != args[5] || installed?.Id != args[5]
                    || installed.Assembly != args[2] || installed.File != Path.GetFileName(dll)
                    || installed.Version != args[7] || !File.ReadAllBytes(dll).SequenceEqual(bytes))
                    throw new Exception("模拟安装结果与清单不一致。");
            }
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("程序集或安装检查失败。" + ex.Message);
            return 1;
        }
    }
}
