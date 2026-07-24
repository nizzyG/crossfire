#nullable enable

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Reflection.Emit;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;

namespace Crossfire.Sim.Tests.Guards
{
    /// <summary>
    /// Reports every place floating-point arithmetic reaches into a namespace
    /// that is supposed to be free of it.
    /// </summary>
    /// <remarks>
    /// <para>
    /// ADR-0002 forecloses float math in the deterministic path, and the reason
    /// is unforgiving: one <c>float</c> reintroduces exactly the cross-platform
    /// divergence that fixed-point exists to remove, and it does so silently, on
    /// one architecture, in the last bit. A discipline that depends on nobody
    /// slipping is not a discipline. This is the mechanism that makes it one.
    /// </para>
    /// <para>
    /// The check reads compiled IL rather than source text, because the thing
    /// worth catching does not have to look like a float in source. The clearest
    /// case:
    /// </para>
    /// <code>
    /// return (long)Math.Sqrt(value);   // no float token anywhere in the line
    /// </code>
    /// <para>
    /// That method takes a <c>long</c>, returns a <c>long</c>, declares no
    /// locals, and computes its answer in double precision. A search for the
    /// word "float" finds nothing; the IL shows a <c>conv.r8</c> and a call into
    /// a method whose signature is <c>float64(float64)</c>. So the guard looks
    /// at three things — signatures, local variables, and the instruction
    /// stream, including what each call resolves to — which between them cover
    /// every way a float can enter a method, be produced inside it, or leave it.
    /// </para>
    /// <para>
    /// What it deliberately does not flag is arithmetic the C# compiler folds
    /// away, such as <c>(long)(0.82 * 65536)</c> written as a constant. That
    /// computation happens once, at build time, on one machine, and leaves an
    /// integer literal behind — there is nothing left at run time to diverge.
    /// Authoring physics constants that way is expected. Reaching a float while
    /// the simulation is running is what must not happen.
    /// </para>
    /// <para>
    /// This lives outside the shared test folder on purpose:
    /// <c>System.Reflection.Metadata</c> is part of .NET 8 but not of the .NET
    /// Standard 2.1 surface Unity compiles against, and the guard is a
    /// continuous-integration gate rather than something the Editor needs to
    /// run. Ticket 3's desync harness inherits the shape of this — a mechanism
    /// that proves a property, plus a deliberate violation proving the mechanism
    /// still works.
    /// </para>
    /// </remarks>
    internal static class FloatFreeAssemblyGuard
    {
        private static readonly ImmutableDictionary<short, OpCode> OpCodesByValue = BuildOpCodeTable();

        /// <summary>
        /// Every floating-point use inside <paramref name="namespacePrefix"/>,
        /// described well enough to fix without opening a disassembler. Empty
        /// means clean.
        /// </summary>
        /// <exception cref="InvalidOperationException">
        /// The prefix matched no types. An empty result would otherwise be
        /// indistinguishable from a clean one, so a namespace that has been
        /// renamed or moved would quietly stop being guarded at the moment it
        /// most needs to be.
        /// </exception>
        internal static IReadOnlyList<string> FindViolations(string assemblyPath, string namespacePrefix)
        {
            if (!File.Exists(assemblyPath))
            {
                throw new FileNotFoundException(
                    "The guard needs a compiled assembly to inspect.",
                    assemblyPath);
            }

            var violations = new List<string>();
            var inspectedTypes = 0;

            using (var stream = File.OpenRead(assemblyPath))
            using (var peReader = new PEReader(stream))
            {
                var metadata = peReader.GetMetadataReader();
                var provider = FloatDetectingSignatureProvider.Instance;

                foreach (var typeHandle in metadata.TypeDefinitions)
                {
                    var type = metadata.GetTypeDefinition(typeHandle);
                    var typeNamespace = metadata.GetString(type.Namespace);

                    if (!typeNamespace.StartsWith(namespacePrefix, StringComparison.Ordinal))
                    {
                        continue;
                    }

                    var typeName = typeNamespace + "." + metadata.GetString(type.Name);
                    inspectedTypes++;

                    InspectFields(metadata, provider, type, typeName, violations);
                    InspectMethods(peReader, metadata, provider, type, typeName, violations);
                }
            }

            if (inspectedTypes == 0)
            {
                throw new InvalidOperationException(
                    "No types in '" + assemblyPath + "' are under '" + namespacePrefix
                    + "'. The guard would report clean without having looked at anything.");
            }

            violations.Sort(StringComparer.Ordinal);
            return violations;
        }

        private static void InspectFields(
            MetadataReader metadata,
            FloatDetectingSignatureProvider provider,
            TypeDefinition type,
            string typeName,
            List<string> violations)
        {
            foreach (var fieldHandle in type.GetFields())
            {
                var field = metadata.GetFieldDefinition(fieldHandle);

                if (field.DecodeSignature(provider, null))
                {
                    violations.Add(typeName + "." + metadata.GetString(field.Name)
                        + ": the field is floating-point");
                }
            }
        }

        private static void InspectMethods(
            PEReader peReader,
            MetadataReader metadata,
            FloatDetectingSignatureProvider provider,
            TypeDefinition type,
            string typeName,
            List<string> violations)
        {
            foreach (var methodHandle in type.GetMethods())
            {
                var method = metadata.GetMethodDefinition(methodHandle);
                var member = typeName + "." + metadata.GetString(method.Name);
                var signature = method.DecodeSignature(provider, null);

                if (signature.ReturnType)
                {
                    violations.Add(member + ": the return type is floating-point");
                }

                foreach (var parameter in signature.ParameterTypes)
                {
                    if (parameter)
                    {
                        violations.Add(member + ": a parameter is floating-point");
                        break;
                    }
                }

                if (method.RelativeVirtualAddress == 0)
                {
                    continue;
                }

                InspectBody(
                    peReader.GetMethodBody(method.RelativeVirtualAddress),
                    metadata,
                    provider,
                    member,
                    violations);
            }
        }

        private static void InspectBody(
            MethodBodyBlock body,
            MetadataReader metadata,
            FloatDetectingSignatureProvider provider,
            string member,
            List<string> violations)
        {
            if (!body.LocalSignature.IsNil)
            {
                var locals = metadata
                    .GetStandaloneSignature(body.LocalSignature)
                    .DecodeLocalSignature(provider, null);

                foreach (var local in locals)
                {
                    if (local)
                    {
                        violations.Add(member + ": a local variable is floating-point");
                        break;
                    }
                }
            }

            foreach (var reason in ScanInstructions(body.GetILBytes(), metadata, provider))
            {
                violations.Add(member + ": " + reason);
            }
        }

        /// <summary>
        /// Walks the instruction stream, reporting floating-point literals,
        /// conversions, indirect access, and calls into floating-point members.
        /// </summary>
        /// <remarks>
        /// The walk has to be a real one. Operand bytes are indistinguishable
        /// from opcodes when read out of order, so scanning for the byte value
        /// of <c>conv.r8</c> would report the constant 108 as a violation and
        /// miss instructions hiding behind a mis-stepped offset. Operand widths
        /// come from <see cref="OpCodes"/> by reflection rather than a
        /// hand-copied table, so the stepping cannot drift out of agreement with
        /// the runtime's own definition.
        /// </remarks>
        private static IEnumerable<string> ScanInstructions(
            byte[]? il,
            MetadataReader metadata,
            FloatDetectingSignatureProvider provider)
        {
            if (il == null)
            {
                yield break;
            }

            var offset = 0;

            while (offset < il.Length)
            {
                var value = (short)il[offset++];

                if (value == 0xFE && offset < il.Length)
                {
                    value = (short)(0xFE00 | il[offset++]);
                }

                if (!OpCodesByValue.TryGetValue(value, out var opCode))
                {
                    // An opcode the runtime does not define means the walk has
                    // lost alignment, and every offset after it is a guess.
                    // Reporting that is honest; carrying on is not.
                    yield return "the instruction stream could not be decoded";
                    yield break;
                }

                var name = opCode.Name ?? "<unnamed>";

                if (IsFloatingPointInstruction(name))
                {
                    yield return "'" + name + "' is a floating-point instruction";
                }

                var operandStart = offset;
                offset += OperandLength(opCode, il, operandStart);

                if (offset > il.Length)
                {
                    yield return "the instruction stream could not be decoded";
                    yield break;
                }

                if (!TakesMetadataToken(opCode))
                {
                    continue;
                }

                var token = BitConverter.ToInt32(il, operandStart);
                var reference = DescribeFloatingPointTarget(metadata, provider, token);

                if (reference != null)
                {
                    yield return "it reaches " + reference;
                }
            }
        }

        private static bool IsFloatingPointInstruction(string name)
        {
            switch (name)
            {
                case "ldc.r4":
                case "ldc.r8":
                case "conv.r4":
                case "conv.r8":
                case "conv.r.un":
                case "ldind.r4":
                case "ldind.r8":
                case "stind.r4":
                case "stind.r8":
                case "ldelem.r4":
                case "ldelem.r8":
                case "stelem.r4":
                case "stelem.r8":
                    return true;
                default:
                    return false;
            }
        }

        private static bool TakesMetadataToken(OpCode opCode)
        {
            switch (opCode.OperandType)
            {
                case OperandType.InlineMethod:
                case OperandType.InlineField:
                case OperandType.InlineTok:
                case OperandType.InlineType:
                case OperandType.InlineSig:
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>
        /// Names the member or type a token points at, if reaching it means
        /// touching a float; otherwise null.
        /// </summary>
        private static string? DescribeFloatingPointTarget(
            MetadataReader metadata,
            FloatDetectingSignatureProvider provider,
            int token)
        {
            var handle = MetadataTokens.EntityHandle(token);

            switch (handle.Kind)
            {
                case HandleKind.MethodDefinition:
                {
                    var method = metadata.GetMethodDefinition((MethodDefinitionHandle)handle);
                    var signature = method.DecodeSignature(provider, null);

                    return SignatureTouchesFloat(signature)
                        ? "'" + metadata.GetString(method.Name) + "', whose signature is floating-point"
                        : null;
                }

                case HandleKind.MemberReference:
                {
                    var member = metadata.GetMemberReference((MemberReferenceHandle)handle);
                    var name = metadata.GetString(member.Name);

                    if (member.GetKind() == MemberReferenceKind.Field)
                    {
                        return member.DecodeFieldSignature(provider, null)
                            ? "'" + name + "', a floating-point field"
                            : null;
                    }

                    return SignatureTouchesFloat(member.DecodeMethodSignature(provider, null))
                        ? "'" + name + "', whose signature is floating-point"
                        : null;
                }

                case HandleKind.FieldDefinition:
                {
                    var field = metadata.GetFieldDefinition((FieldDefinitionHandle)handle);

                    return field.DecodeSignature(provider, null)
                        ? "'" + metadata.GetString(field.Name) + "', a floating-point field"
                        : null;
                }

                case HandleKind.StandaloneSignature:
                {
                    var signature = metadata.GetStandaloneSignature((StandaloneSignatureHandle)handle);

                    return SignatureTouchesFloat(signature.DecodeMethodSignature(provider, null))
                        ? "an indirect call with a floating-point signature"
                        : null;
                }

                case HandleKind.TypeReference:
                {
                    var type = metadata.GetTypeReference((TypeReferenceHandle)handle);
                    var name = metadata.GetString(type.Namespace) + "." + metadata.GetString(type.Name);

                    return FloatDetectingSignatureProvider.IsFloatingPointTypeName(name)
                        ? "the type '" + name + "'"
                        : null;
                }

                default:
                    return null;
            }
        }

        private static bool SignatureTouchesFloat(MethodSignature<bool> signature)
        {
            if (signature.ReturnType)
            {
                return true;
            }

            foreach (var parameter in signature.ParameterTypes)
            {
                if (parameter)
                {
                    return true;
                }
            }

            return false;
        }

        private static int OperandLength(OpCode opCode, byte[] il, int operandStart)
        {
            switch (opCode.OperandType)
            {
                case OperandType.InlineNone:
                    return 0;
                case OperandType.ShortInlineBrTarget:
                case OperandType.ShortInlineI:
                case OperandType.ShortInlineVar:
                    return 1;
                case OperandType.InlineVar:
                    return 2;
                case OperandType.InlineBrTarget:
                case OperandType.InlineField:
                case OperandType.InlineI:
                case OperandType.InlineMethod:
                case OperandType.InlineSig:
                case OperandType.InlineString:
                case OperandType.InlineTok:
                case OperandType.InlineType:
                case OperandType.ShortInlineR:
                    return 4;
                case OperandType.InlineI8:
                case OperandType.InlineR:
                    return 8;
                case OperandType.InlineSwitch:
                    if (operandStart + 4 > il.Length)
                    {
                        return il.Length;
                    }

                    return 4 + (4 * BitConverter.ToInt32(il, operandStart));
                default:
                    return il.Length;
            }
        }

        private static ImmutableDictionary<short, OpCode> BuildOpCodeTable()
        {
            var builder = ImmutableDictionary.CreateBuilder<short, OpCode>();

            foreach (var field in typeof(OpCodes).GetFields())
            {
                if (field.GetValue(null) is OpCode opCode)
                {
                    builder[opCode.Value] = opCode;
                }
            }

            return builder.ToImmutable();
        }
    }
}
