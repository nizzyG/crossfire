#nullable enable

using System;
using System.Collections.Immutable;
using System.Reflection.Metadata;

namespace Crossfire.Sim.Tests.Guards
{
    /// <summary>
    /// Decodes metadata signatures down to a single question: does this touch a
    /// floating-point type anywhere inside it?
    /// </summary>
    /// <remarks>
    /// Signatures nest — an array of a generic instantiation over a by-ref
    /// pointer — so answering needs a walk rather than a comparison.
    /// <see cref="SignatureDecoder{TType, TGenericContext}"/> already knows how
    /// to do the walking and asks a provider what each piece means; making the
    /// provider's type "is it floating-point" collapses the whole traversal into
    /// a boolean that propagates outward through every composition.
    /// </remarks>
    internal sealed class FloatDetectingSignatureProvider :
        ISignatureTypeProvider<bool, object?>
    {
        internal static readonly FloatDetectingSignatureProvider Instance =
            new FloatDetectingSignatureProvider();

        private FloatDetectingSignatureProvider()
        {
        }

        /// <summary>
        /// Types that are floating-point, or close enough that the simulation
        /// should not be reaching for them.
        /// </summary>
        /// <remarks>
        /// <c>Half</c> is float math at lower precision. <c>Decimal</c> is
        /// actually deterministic, but it is not the format the simulation runs
        /// in, and a value that arrives as one is a translation that skipped
        /// <see cref="Crossfire.Sim.FixedPoint.Fix64"/> — worth surfacing either
        /// way.
        /// </remarks>
        internal static bool IsFloatingPointTypeName(string fullName)
        {
            switch (fullName)
            {
                case "System.Single":
                case "System.Double":
                case "System.Half":
                case "System.Decimal":
                    return true;
                default:
                    return false;
            }
        }

        public bool GetPrimitiveType(PrimitiveTypeCode typeCode)
        {
            return typeCode == PrimitiveTypeCode.Single || typeCode == PrimitiveTypeCode.Double;
        }

        public bool GetTypeFromDefinition(
            MetadataReader reader,
            TypeDefinitionHandle handle,
            byte rawTypeKind)
        {
            var type = reader.GetTypeDefinition(handle);

            return IsFloatingPointTypeName(
                reader.GetString(type.Namespace) + "." + reader.GetString(type.Name));
        }

        public bool GetTypeFromReference(
            MetadataReader reader,
            TypeReferenceHandle handle,
            byte rawTypeKind)
        {
            var type = reader.GetTypeReference(handle);

            return IsFloatingPointTypeName(
                reader.GetString(type.Namespace) + "." + reader.GetString(type.Name));
        }

        public bool GetTypeFromSpecification(
            MetadataReader reader,
            object? genericContext,
            TypeSpecificationHandle handle,
            byte rawTypeKind)
        {
            return reader.GetTypeSpecification(handle).DecodeSignature(this, genericContext);
        }

        public bool GetSZArrayType(bool elementType)
        {
            return elementType;
        }

        public bool GetArrayType(bool elementType, ArrayShape shape)
        {
            return elementType;
        }

        public bool GetByReferenceType(bool elementType)
        {
            return elementType;
        }

        public bool GetPointerType(bool elementType)
        {
            return elementType;
        }

        public bool GetPinnedType(bool elementType)
        {
            return elementType;
        }

        public bool GetModifiedType(bool modifier, bool unmodifiedType, bool isRequired)
        {
            return modifier || unmodifiedType;
        }

        public bool GetGenericInstantiation(bool genericType, ImmutableArray<bool> typeArguments)
        {
            if (genericType)
            {
                return true;
            }

            foreach (var argument in typeArguments)
            {
                if (argument)
                {
                    return true;
                }
            }

            return false;
        }

        public bool GetFunctionPointerType(MethodSignature<bool> signature)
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

        /// <summary>
        /// A generic parameter is a placeholder; whatever it stands for is
        /// checked where it is supplied, at the instantiation.
        /// </summary>
        public bool GetGenericMethodParameter(object? genericContext, int index)
        {
            return false;
        }

        /// <inheritdoc cref="GetGenericMethodParameter"/>
        public bool GetGenericTypeParameter(object? genericContext, int index)
        {
            return false;
        }
    }
}
