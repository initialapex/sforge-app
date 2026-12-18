// ViewModel rules checked on the compiled assembly (mvvm skill, architecture test).
//
// Reads the IL of every ViewModel (a type whose name ends in "ViewModel", with its nested and
// compiler-generated types: async state machines, lambdas) and fails on:
//   M1  a UI type: PresentationFramework, PresentationCore, System.Windows.Forms, MaterialDesignThemes
//       (DialogHost, PackIconKind), System.Windows.Threading (Dispatcher)
//   M2  Application.Current
//   A1  Task.Wait / WaitAll / WaitAny, Task<T>.Result, ValueTask<T>.Result, or GetAwaiter().GetResult()
//   A2  an async void method that is not an event handler (object sender, XxxEventArgs e)
//
// Copied into the project and owned by it. C# 7.3, so it compiles in .NET Framework test projects too.
// On .NET Framework the test project needs the System.Reflection.Metadata package.

// The #if keeps C# 7.3 compiling; a .NET Framework project with nullable enabled can drop it.
#if NETCOREAPP
#nullable disable
#endif

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using Xunit;

namespace Sforge.App.Tests
{
    public class ViewModelRulesTests
    {
        // The assemblies that hold ViewModels: one type from each.
        private static readonly Assembly[] ViewModelAssemblies =
        {
            typeof(Sforge.App.ViewModels.MainViewModel).Assembly,
        };

        // Violations kept on purpose, with the reason. The key is the line the test prints for it.
        // An entry that no longer matches a violation fails the test, so the list only shrinks.
        private static readonly Dictionary<string, string> Allowed = new Dictionary<string, string>
        {
            // { "MyApp.ViewModels.OldViewModel: M1 uses System.Windows.MessageBox", "removed with the settings rework" },
        };

        [Fact]
        public void ViewModels_FollowTheRules()
        {
            var found = new SortedSet<string>(StringComparer.Ordinal);
            foreach (var assembly in ViewModelAssemblies)
            {
                found.UnionWith(ViewModelRules.Check(assembly.Location));
            }

            var violations = found.Where(v => !Allowed.ContainsKey(v)).ToList();
            var stale = Allowed.Keys.Where(k => !found.Contains(k)).OrderBy(k => k, StringComparer.Ordinal).ToList();

            var report = new List<string>();
            if (violations.Count > 0)
            {
                report.Add("ViewModels break the MVVM rules (fix them, or add the line to Allowed with a reason):");
                report.AddRange(violations.Select(v => "  " + v));
            }

            if (stale.Count > 0)
            {
                report.Add("Allowed entries that no longer occur (remove them):");
                report.AddRange(stale.Select(v => "  " + v));
            }

            Assert.True(report.Count == 0, string.Join(Environment.NewLine, report));
        }
    }

    // The walker must step over the variable-length operand of the IL switch (a 4-byte count, then count 4-byte targets).
    public class ViewModelRulesIlWalkerTests
    {
        [Fact]
        public void SkipSwitchOperand_StopsAfterTheLastTarget()
        {
            // Count 2, targets 0x00000028 and 0x00000028, then a ret (0x2A) that must be the next opcode.
            var il = new byte[] { 2, 0, 0, 0, 0x28, 0, 0, 0, 0x28, 0, 0, 0, 0x2A };
            unsafe
            {
                fixed (byte* start = il)
                {
                    var reader = new BlobReader(start, il.Length);
                    ViewModelRules.SkipSwitchOperand(ref reader);

                    Assert.Equal(12, reader.Offset);
                    Assert.Equal(0x2A, reader.ReadByte());
                }
            }
        }
    }

    internal static class ViewModelRules
    {
        private static readonly HashSet<string> UiAssemblies = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "PresentationFramework", "PresentationCore", "System.Windows.Forms", "System.Windows.Controls.Ribbon",
            "PresentationFramework.Aero", "PresentationFramework.Aero2", "PresentationFramework.Classic",
            "PresentationFramework.Luna", "PresentationFramework.Royale", "MaterialDesignThemes.Wpf",
        };

        private static readonly HashSet<string> BlockingMembers = new HashSet<string>(StringComparer.Ordinal)
        {
            "System.Threading.Tasks.Task::Wait", "System.Threading.Tasks.Task::WaitAll",
            "System.Threading.Tasks.Task::WaitAny", "System.Threading.Tasks.Task`1::get_Result",
            "System.Threading.Tasks.ValueTask`1::get_Result",
        };

        private static readonly Dictionary<short, OperandType> Operands = typeof(OpCodes)
            .GetFields(BindingFlags.Public | BindingFlags.Static)
            .Select(f => (OpCode)f.GetValue(null))
            .GroupBy(o => o.Value)
            .ToDictionary(g => g.Key, g => g.First().OperandType);

        // The operand of an IL switch: a 4-byte count, then count 4-byte branch targets.
        internal static void SkipSwitchOperand(ref BlobReader il)
        {
            // Read the count first: 'il.Offset += 4 * il.ReadInt32()' reads Offset before the count, losing the 4 count bytes.
            var count = il.ReadInt32();
            il.Offset += 4 * count;
        }

        public static IEnumerable<string> Check(string path)
        {
            var found = new HashSet<string>(StringComparer.Ordinal);
            using (var stream = File.OpenRead(path))
            using (var pe = new PEReader(stream))
            {
                var md = pe.GetMetadataReader();
                var names = new TypeNames(md);
                foreach (var typeHandle in md.TypeDefinitions)
                {
                    var owner = OwningViewModel(md, typeHandle);
                    if (owner == null)
                    {
                        continue;
                    }

                    var type = md.GetTypeDefinition(typeHandle);
                    var report = new Action<string, string>((rule, what) => found.Add(owner + ": " + rule + " " + what));
                    CheckSignatures(md, names, type, report);
                    foreach (var methodHandle in type.GetMethods())
                    {
                        CheckMethod(md, pe, names, md.GetMethodDefinition(methodHandle), report);
                    }
                }
            }

            return found;
        }

        // The ViewModel a type belongs to: itself or the nearest declaring type whose name ends in ViewModel.
        private static string OwningViewModel(MetadataReader md, TypeDefinitionHandle handle)
        {
            string owner = null;
            while (!handle.IsNil)
            {
                var type = md.GetTypeDefinition(handle);
                var name = md.GetString(type.Name);
                var tick = name.IndexOf('`');
                if ((tick < 0 ? name : name.Substring(0, tick)).EndsWith("ViewModel", StringComparison.Ordinal))
                {
                    owner = FullName(md, handle);
                }

                handle = type.GetDeclaringType();
            }

            return owner;
        }

        private static string FullName(MetadataReader md, TypeDefinitionHandle handle)
        {
            var type = md.GetTypeDefinition(handle);
            var declaring = type.GetDeclaringType();
            var name = md.GetString(type.Name);
            if (!declaring.IsNil)
            {
                return FullName(md, declaring) + "+" + name;
            }

            var ns = md.GetString(type.Namespace);
            return ns.Length == 0 ? name : ns + "." + name;
        }

        private static void CheckSignatures(MetadataReader md, TypeNames names, TypeDefinition type, Action<string, string> report)
        {
            if (!type.BaseType.IsNil)
            {
                CheckTypes(names.Of(type.BaseType), report);
            }

            foreach (var i in type.GetInterfaceImplementations())
            {
                CheckTypes(names.Of(md.GetInterfaceImplementation(i).Interface), report);
            }

            foreach (var f in type.GetFields())
            {
                CheckTypes(md.GetFieldDefinition(f).DecodeSignature(names, null), report);
            }

            foreach (var p in type.GetProperties())
            {
                CheckSignature(md.GetPropertyDefinition(p).DecodeSignature(names, null), report);
            }

            foreach (var e in type.GetEvents())
            {
                CheckTypes(names.Of(md.GetEventDefinition(e).Type), report);
            }
        }

        private static void CheckMethod(MetadataReader md, PEReader pe, TypeNames names, MethodDefinition method, Action<string, string> report)
        {
            var signature = method.DecodeSignature(names, null);
            CheckSignature(signature, report);
            if (IsAsync(md, method) && IsVoid(md, method) && !IsEventHandler(signature))
            {
                report("A2", "async void " + md.GetString(method.Name));
            }

            if (method.RelativeVirtualAddress == 0)
            {
                return;
            }

            var body = pe.GetMethodBody(method.RelativeVirtualAddress);
            if (!body.LocalSignature.IsNil)
            {
                var locals = md.GetStandaloneSignature(body.LocalSignature).DecodeLocalSignature(names, null);
                foreach (var local in locals)
                {
                    CheckTypes(local, report);
                }
            }

            var getResult = 0;
            var isCompleted = 0;
            var il = body.GetILReader();
            while (il.RemainingBytes > 0)
            {
                short code = il.ReadByte();
                if (code == 0xFE)
                {
                    code = (short)(0xFE00 | il.ReadByte());
                }

                OperandType operand;
                if (!Operands.TryGetValue(code, out operand))
                {
                    break;
                }

                switch (operand)
                {
                    case OperandType.InlineNone:
                        break;
                    case OperandType.ShortInlineBrTarget:
                    case OperandType.ShortInlineI:
                    case OperandType.ShortInlineVar:
                        il.Offset += 1;
                        break;
                    case OperandType.InlineVar:
                        il.Offset += 2;
                        break;
                    case OperandType.InlineI8:
                    case OperandType.InlineR:
                        il.Offset += 8;
                        break;
                    case OperandType.InlineSwitch:
                        SkipSwitchOperand(ref il);
                        break;
                    case OperandType.InlineMethod:
                    case OperandType.InlineField:
                    case OperandType.InlineType:
                    case OperandType.InlineTok:
                        var member = CheckToken(md, names, MetadataTokens.EntityHandle(il.ReadInt32()), report);
                        if (member.EndsWith("::GetResult", StringComparison.Ordinal) && member.Contains("Awaiter"))
                        {
                            getResult++;
                        }
                        else if (member.EndsWith("::get_IsCompleted", StringComparison.Ordinal) && member.Contains("Awaiter"))
                        {
                            isCompleted++;
                        }

                        break;
                    default:
                        il.Offset += 4;
                        break;
                }
            }

            // Every await reads IsCompleted once and calls GetResult once; a GetResult without one blocks.
            if (getResult > isCompleted)
            {
                report("A1", "blocks with GetAwaiter().GetResult()");
            }
        }

        // Checks the types a token names and returns "Type::member" for a method or field, or "" otherwise.
        private static string CheckToken(MetadataReader md, TypeNames names, EntityHandle handle, Action<string, string> report)
        {
            switch (handle.Kind)
            {
                case HandleKind.TypeReference:
                case HandleKind.TypeSpecification:
                    CheckTypes(names.Of(handle), report);
                    return "";
                case HandleKind.MethodSpecification:
                    var spec = md.GetMethodSpecification((MethodSpecificationHandle)handle);
                    foreach (var argument in spec.DecodeSignature(names, null))
                    {
                        CheckTypes(argument, report);
                    }

                    return CheckToken(md, names, spec.Method, report);
                case HandleKind.MemberReference:
                    var reference = md.GetMemberReference((MemberReferenceHandle)handle);
                    var parent = reference.Parent.Kind == HandleKind.TypeReference || reference.Parent.Kind == HandleKind.TypeSpecification
                        ? names.Of(reference.Parent)
                        : (IReadOnlyList<string>)new string[0];
                    var member = (parent.Count > 0 ? TypeNames.NameOnly(parent[0]) : "") + "::" + md.GetString(reference.Name);
                    if (member == "System.Windows.Application::get_Current")
                    {
                        report("M2", "uses Application.Current");
                        return member;
                    }

                    if (BlockingMembers.Contains(member))
                    {
                        report("A1", "blocks with " + member.Replace("`1", "<T>").Replace("::get_", ".").Replace("::", "."));
                    }

                    // A member of a UI type is reported once, as its type.
                    if (parent.Count > 0 && IsUi(parent[0]))
                    {
                        CheckTypes(parent.Take(1).ToList(), report);
                        return member;
                    }

                    CheckTypes(parent, report);
                    if (reference.GetKind() == MemberReferenceKind.Method)
                    {
                        CheckSignature(reference.DecodeMethodSignature(names, null), report);
                    }
                    else
                    {
                        CheckTypes(reference.DecodeFieldSignature(names, null), report);
                    }

                    return member;
                default:
                    return "";
            }
        }

        private static void CheckSignature(MethodSignature<IReadOnlyList<string>> signature, Action<string, string> report)
        {
            CheckTypes(signature.ReturnType, report);
            foreach (var parameter in signature.ParameterTypes)
            {
                CheckTypes(parameter, report);
            }
        }

        // Each entry is "[assembly]Namespace.Type".
        private static void CheckTypes(IReadOnlyList<string> types, Action<string, string> report)
        {
            foreach (var entry in types)
            {
                if (IsUi(entry))
                {
                    report("M1", "uses " + TypeNames.NameOnly(entry).Replace("`1", "<T>"));
                }
            }
        }

        private static bool IsUi(string entry)
        {
            var assembly = entry.Substring(1, entry.IndexOf(']') - 1);
            return UiAssemblies.Contains(assembly)
                || TypeNames.NameOnly(entry).StartsWith("System.Windows.Threading.", StringComparison.Ordinal);
        }

        private static bool IsAsync(MetadataReader md, MethodDefinition method)
        {
            foreach (var a in method.GetCustomAttributes())
            {
                var ctor = md.GetCustomAttribute(a).Constructor;
                if (ctor.Kind == HandleKind.MemberReference)
                {
                    var parent = md.GetMemberReference((MemberReferenceHandle)ctor).Parent;
                    if (parent.Kind == HandleKind.TypeReference
                        && md.GetString(md.GetTypeReference((TypeReferenceHandle)parent).Name) == "AsyncStateMachineAttribute")
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private static bool IsVoid(MetadataReader md, MethodDefinition method)
        {
            var blob = md.GetBlobReader(method.Signature);
            var header = blob.ReadSignatureHeader();
            if (header.IsGeneric)
            {
                blob.ReadCompressedInteger();
            }

            blob.ReadCompressedInteger();
            return blob.ReadSignatureTypeCode() == SignatureTypeCode.Void;
        }

        private static bool IsEventHandler(MethodSignature<IReadOnlyList<string>> signature)
        {
            return signature.ParameterTypes.Length == 2
                && signature.ParameterTypes[0].Count == 0
                && signature.ParameterTypes[1].Count > 0
                && signature.ParameterTypes[1][0].EndsWith("EventArgs", StringComparison.Ordinal);
        }
    }

    // Decodes signatures into the named types they mention, each as "[assembly]Namespace.Type".
    internal sealed class TypeNames : ISignatureTypeProvider<IReadOnlyList<string>, object>
    {
        private static readonly IReadOnlyList<string> None = new string[0];
        private readonly MetadataReader _md;
        private readonly string _self;

        public TypeNames(MetadataReader md)
        {
            _md = md;
            _self = md.GetString(md.GetAssemblyDefinition().Name);
        }

        public static string NameOnly(string entry)
        {
            return entry.Substring(entry.IndexOf(']') + 1);
        }

        public IReadOnlyList<string> Of(EntityHandle handle)
        {
            switch (handle.Kind)
            {
                case HandleKind.TypeReference:
                    return GetTypeFromReference(_md, (TypeReferenceHandle)handle, 0);
                case HandleKind.TypeDefinition:
                    return GetTypeFromDefinition(_md, (TypeDefinitionHandle)handle, 0);
                case HandleKind.TypeSpecification:
                    return _md.GetTypeSpecification((TypeSpecificationHandle)handle).DecodeSignature(this, null);
                default:
                    return None;
            }
        }

        public IReadOnlyList<string> GetTypeFromReference(MetadataReader reader, TypeReferenceHandle handle, byte rawTypeKind)
        {
            var type = reader.GetTypeReference(handle);
            var name = reader.GetString(type.Name);
            var scope = type.ResolutionScope;
            if (scope.Kind == HandleKind.TypeReference)
            {
                var outer = GetTypeFromReference(reader, (TypeReferenceHandle)scope, rawTypeKind)[0];
                return new[] { outer + "+" + name };
            }

            var ns = reader.GetString(type.Namespace);
            var assembly = scope.Kind == HandleKind.AssemblyReference
                ? reader.GetString(reader.GetAssemblyReference((AssemblyReferenceHandle)scope).Name)
                : _self;
            return new[] { "[" + assembly + "]" + (ns.Length == 0 ? name : ns + "." + name) };
        }

        public IReadOnlyList<string> GetTypeFromDefinition(MetadataReader reader, TypeDefinitionHandle handle, byte rawTypeKind)
        {
            var type = reader.GetTypeDefinition(handle);
            var ns = reader.GetString(type.Namespace);
            var name = reader.GetString(type.Name);
            return new[] { "[" + _self + "]" + (ns.Length == 0 ? name : ns + "." + name) };
        }

        public IReadOnlyList<string> GetTypeFromSpecification(MetadataReader reader, object genericContext, TypeSpecificationHandle handle, byte rawTypeKind)
        {
            return reader.GetTypeSpecification(handle).DecodeSignature(this, genericContext);
        }

        public IReadOnlyList<string> GetGenericInstantiation(IReadOnlyList<string> genericType, ImmutableArray<IReadOnlyList<string>> typeArguments)
        {
            return genericType.Concat(typeArguments.SelectMany(t => t)).ToList();
        }

        public IReadOnlyList<string> GetPrimitiveType(PrimitiveTypeCode typeCode) { return None; }
        public IReadOnlyList<string> GetSZArrayType(IReadOnlyList<string> elementType) { return elementType; }
        public IReadOnlyList<string> GetArrayType(IReadOnlyList<string> elementType, ArrayShape shape) { return elementType; }
        public IReadOnlyList<string> GetByReferenceType(IReadOnlyList<string> elementType) { return elementType; }
        public IReadOnlyList<string> GetPointerType(IReadOnlyList<string> elementType) { return elementType; }
        public IReadOnlyList<string> GetPinnedType(IReadOnlyList<string> elementType) { return elementType; }
        public IReadOnlyList<string> GetGenericMethodParameter(object genericContext, int index) { return None; }
        public IReadOnlyList<string> GetGenericTypeParameter(object genericContext, int index) { return None; }
        public IReadOnlyList<string> GetFunctionPointerType(MethodSignature<IReadOnlyList<string>> signature) { return None; }
        public IReadOnlyList<string> GetModifiedType(IReadOnlyList<string> modifier, IReadOnlyList<string> unmodifiedType, bool isRequired) { return unmodifiedType; }
    }
}
