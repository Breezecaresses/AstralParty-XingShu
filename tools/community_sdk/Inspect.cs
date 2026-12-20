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
    static int Main(string[] args)
    {
        try
        {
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
