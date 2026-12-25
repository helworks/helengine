using System.Buffers.Binary;
using System.Text;

namespace helengine {
    /// <summary>Reads bounded D3D9 Shader Model 3 CTAB metadata from real bytecode without D3DX or a graphics device.</summary>
    public sealed class ShaderModel3ConstantTableReader {
        /// <summary>Owns a bounded copy of the CTAB payload whose internal offsets are relative to its header.</summary>
        readonly byte[] Table;
        /// <summary>Retains the engine's slot-shift policy for reflected physical register indices.</summary>
        readonly ShaderBindingPolicy Policy;
        /// <summary>Identifies the verified shader stage and its register limits.</summary>
        readonly ShaderStage Stage;

        /// <summary>Creates a reader only after bytecode framing and the constant table have been validated.</summary>
        ShaderModel3ConstantTableReader(byte[] table, ShaderBindingPolicy policy, ShaderStage stage) {
            Table = table;
            Policy = policy;
            Stage = stage;
        }

        /// <summary>Reads float-register buffers and combined samplers; unsupported register files and malformed metadata fail explicitly.</summary>
        /// <param name="bytecode">Complete little-endian vs_3_0 or ps_3_0 token stream including CTAB and END.</param>
        /// <param name="policy">Existing logical set and resource-slot shifts.</param>
        /// <returns>Bindings preserving physical cN/sN indices, logical names, byte sizes and constant-member offsets.</returns>
        public static ShaderBinding[] ReadBindings(byte[] bytecode, ShaderBindingPolicy policy) {
            ArgumentNullException.ThrowIfNull(bytecode);
            ArgumentNullException.ThrowIfNull(policy);
            if (bytecode.Length < 8 || bytecode.Length % 4 != 0)
                throw new InvalidDataException("SM3 bytecode must contain complete DWORD tokens.");
            uint version = BinaryPrimitives.ReadUInt32LittleEndian(bytecode);
            ShaderStage stage = version == 0xfffe0300 ? ShaderStage.Vertex : version == 0xffff0300 ? ShaderStage.Pixel : throw new InvalidDataException("Only verified vs_3_0 and ps_3_0 bytecode is supported.");
            byte[] table = null;
            bool ended = false;
            for (int position = 4; position < bytecode.Length;) {
                uint token = BinaryPrimitives.ReadUInt32LittleEndian(bytecode.AsSpan(position, 4));
                if (token == 0xffff) {
                    if (position != bytecode.Length - 4)
                        throw new InvalidDataException("Unexpected data after SM3 END.");
                    ended = true;
                    break;
                }
                int count = (token & 0xffff) == 0xfffe ? (int)((token >> 16) & 0x7fff) : (int)((token >> 24) & 0xf);
                long next = (long)position + 4L + count * 4L;
                if (next > bytecode.Length)
                    throw new InvalidDataException("SM3 token payload exceeds the bytecode length.");
                if ((token & 0xffff) == 0xfffe && count > 0 && BinaryPrimitives.ReadUInt32LittleEndian(bytecode.AsSpan(position + 4, 4)) == 0x42415443) {
                    if (table != null || count < 8)
                        throw new InvalidDataException("SM3 requires one complete CTAB header.");
                    table = bytecode.AsSpan(position + 8, count * 4 - 4).ToArray();
                }
                position = (int)next;
            }
            if (!ended || table == null)
                throw new InvalidDataException("SM3 bytecode is missing END or CTAB metadata; stripped metadata is not assumed compatible.");
            ShaderModel3ConstantTableReader reader = new(table, policy, stage);
            if (reader.U32(0) != 28 || reader.U32(8) != version)
                throw new InvalidDataException("Incompatible SM3 constant-table header or version.");
            return reader.ReadConstants();
        }

        /// <summary>Converts each reflected register range to the existing shared binding model.</summary>
        ShaderBinding[] ReadConstants() {
            int count = Offset(U32(12));
            int start = Offset(U32(16));
            Range(start, (long)count * 20);
            List<ShaderBinding> bindings = new();
            HashSet<string> names = new(StringComparer.Ordinal);
            HashSet<int> samplerSlots = new();
            for (int index = 0; index < count; index++) {
                int info = start + index * 20;
                string name = Text(U32(info));
                if (!names.Add(name))
                    throw new InvalidDataException("Duplicate SM3 constant name: " + name);
                int set = U16(info + 4), register = U16(info + 6), registerCount = U16(info + 8);
                int type = Offset(U32(info + 12));
                Range(type, 16);
                if (registerCount <= 0)
                    throw new InvalidDataException("SM3 constant has no register storage: " + name);
                if (set == 2) {
                    int remaining = (Stage == ShaderStage.Vertex ? 256 : 224) - register;
                    int registers = ReadType(type, 0, remaining, out string typeName, out ShaderConstantMember[] members);
                    if (registerCount > registers)
                        throw new InvalidDataException("SM3 float constant exceeds its declared register range: " + name);
                    if (members.Length == 0)
                        members = [new ShaderConstantMember(name, typeName, 0, registers * 16)];
                    // FXC trims inactive trailing members from RegisterCount, while CTAB retains the complete declared type.
                    // Keep that logical type size so the same authored material bytes work across APIs.
                    bindings.Add(new ShaderBinding(name, ShaderResourceType.ConstantBuffer, Policy.DefaultSpace, Policy.GetSlot(ShaderResourceType.ConstantBuffer, register), registers * 16, members));
                }
                else if (set == 3) {
                    int objectType = U16(type + 2);
                    if (U16(type) != 4 || U16(type + 8) > 1 || registerCount != 1 || register >= (Stage == ShaderStage.Vertex ? 4 : 16))
                        throw new InvalidDataException("SM3 sampler arrays or register ranges are unsupported: " + name);
                    // A D3D9 sampler binds both the texture and its filtering state at one stage-local register.
                    if (!samplerSlots.Add(register)) {
                        throw new InvalidDataException("Duplicate SM3 sampler register s" + register + " for " + name + ".");
                    }
                    ShaderResourceType textureType = objectType == 12 ? ShaderResourceType.Texture2D : objectType == 14 ? ShaderResourceType.TextureCube : throw new NotSupportedException("Unsupported SM3 sampler type: " + objectType);
                    bindings.Add(new ShaderBinding(name, textureType, Policy.DefaultSpace, Policy.GetSlot(textureType, register), 0, []));
                    bindings.Add(new ShaderBinding(name, ShaderResourceType.Sampler, Policy.DefaultSpace, Policy.GetSlot(ShaderResourceType.Sampler, register), 0, []));
                }
                else
                    throw new NotSupportedException("SM3 integer and boolean register files require a distinct upload contract; register set " + set + " was not read as float storage.");
            }
            ShaderBinding[] constants = bindings.Where(binding => binding.Type == ShaderResourceType.ConstantBuffer).OrderBy(binding => binding.Slot).ToArray();
            for (int index = 1; index < constants.Length; index++) {
                if ((long)constants[index - 1].Slot * 16 + constants[index - 1].Size > (long)constants[index].Slot * 16)
                    throw new NotSupportedException("SM3 optimized constants overlap a declared logical buffer; use explicit non-overlapping register ranges.");
            }
            return bindings.ToArray();
        }

        /// <summary>Reads register-aligned float types, matrices, arrays and struct members with bounded recursive metadata traversal.</summary>
        int ReadType(int offset, int depth, int remaining, out string typeName, out ShaderConstantMember[] members) {
            if (depth > 32)
                throw new InvalidDataException("SM3 constant type nesting is too deep.");
            if (remaining <= 0)
                throw new InvalidDataException("SM3 constant starts outside the available float registers.");
            Range(offset, 16);
            int kind = U16(offset), type = U16(offset + 2), rows = U16(offset + 4), columns = U16(offset + 6), elements = U16(offset + 8), memberCount = U16(offset + 10);
            members = [];
            int registers;
            if (kind == 5) {
                int start = Offset(U32(offset + 12));
                Range(start, (long)memberCount * 8);
                if (memberCount == 0 || elements > 1)
                    throw new NotSupportedException("Empty SM3 structs and struct arrays are not supported.");
                if (memberCount > remaining)
                    throw new InvalidDataException("SM3 struct has more members than remaining float registers.");
                List<ShaderConstantMember> fields = new();
                HashSet<string> fieldNames = new(StringComparer.Ordinal);
                registers = 0;
                typeName = "struct";
                for (int i = 0; i < memberCount; i++) {
                    string name = Text(U32(start + i * 8));
                    if (!fieldNames.Add(name))
                        throw new InvalidDataException("Duplicate SM3 field name: " + name);
                    int child = ReadType(Offset(U32(start + i * 8 + 4)), depth + 1, remaining - registers, out string childType, out ShaderConstantMember[] nested);
                    if (nested.Length == 0)
                        fields.Add(new ShaderConstantMember(name, childType, registers * 16, child * 16));
                    else {
                        foreach (ShaderConstantMember field in nested)
                            fields.Add(new ShaderConstantMember(name + "." + field.Name, field.Type, registers * 16 + field.Offset, field.Size));
                    }
                    registers = checked(registers + child);
                }
                members = fields.ToArray();
                return registers;
            }
            if (type != 3 || rows < 1 || rows > 4 || columns < 1 || columns > 4)
                throw new NotSupportedException("Only verified float SM3 constant types are supported.");
            if ((kind == 0 && (rows != 1 || columns != 1)) || (kind == 1 && rows != 1)) {
                throw new InvalidDataException("SM3 scalar or vector dimensions do not fit a single register.");
            }
            if (kind == 0 || kind == 1) {
                registers = 1;
                typeName = columns == 1 ? "float" : "float" + columns;
            }
            else if (kind == 2 || kind == 3) {
                registers = kind == 2 ? rows : columns;
                typeName = "float" + rows + "x" + columns;
            }
            else
                throw new NotSupportedException("Unsupported SM3 constant class: " + kind);
            if (elements > 1) {
                registers = checked(registers * elements);
                typeName += "[" + elements + "]";
            }
            if (registers > remaining)
                throw new InvalidDataException("SM3 logical type exceeds the remaining float registers.");
            return registers;
        }

        /// <summary>Reads one checked little-endian CTAB word.</summary>
        int U16(int offset) {
            Range(offset, 2);
            return BinaryPrimitives.ReadUInt16LittleEndian(Table.AsSpan(offset, 2));
        }
        /// <summary>Reads one checked little-endian CTAB DWORD.</summary>
        uint U32(int offset) {
            Range(offset, 4);
            return BinaryPrimitives.ReadUInt32LittleEndian(Table.AsSpan(offset, 4));
        }
        /// <summary>Rejects metadata offsets that cannot address this bounded table.</summary>
        int Offset(uint value) {
            if (value > Table.Length)
                throw new InvalidDataException("SM3 metadata offset exceeds CTAB.");
            return (int)value;
        }
        /// <summary>Validates a byte range without overflowing intermediate arithmetic.</summary>
        void Range(int offset, long length) {
            if (offset < 0 || length < 0 || (long)offset + length > Table.Length)
                throw new InvalidDataException("SM3 metadata range exceeds CTAB.");
        }
        /// <summary>Reads a terminated UTF8 name inside CTAB and rejects missing terminators or empty names.</summary>
        string Text(uint offset) {
            int start = Offset(offset), end = Array.IndexOf(Table, (byte)0, start);
            if (end <= start)
                throw new InvalidDataException("SM3 constant names must be nonempty and terminated inside CTAB.");
            return new UTF8Encoding(false, true).GetString(Table, start, end - start);
        }
    }
}
