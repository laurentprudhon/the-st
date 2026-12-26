using System.Collections.Immutable;
using TheST.Machine.Cpu;

namespace TheST.Emulator.Analysis.ReverseC;

/// <summary>The tier a family's statement is emitted from: the highest tier it has a form in.</summary>
public enum LoweringTier
{
    /// <summary>Tier 1 — a typed C operator statement whose lowering is the exact bytes.</summary>
    Operator,

    /// <summary>Tier 2 — a mnemonic intrinsic call, <c>name(args)</c>.</summary>
    Intrinsic,

    /// <summary>Tier 3 — a structured sugar over the branch intrinsics (the compiler's, never the decompiler's).</summary>
    Sugar,

    /// <summary>No spelling: the encoding is not an instruction (vector 4).</summary>
    Refused
}

/// <summary>
/// One row of the lowering table: one <see cref="M68000.Family"/> and its three tiers. The table is
/// data in the library — a row per family, in the decoder's own enum order — so the compiler's inverse
/// is total over the 65 536 first words by construction: every family the decoder produces has a
/// tier-2 spelling, the tier-1 operator forms are the subset whose deterministic lowering is the exact
/// bytes, and the tier-3 sugars are fixed branch patterns.
/// </summary>
public sealed record LoweringRow(
    M68000.Family Family,
    string Mnemonic,
    LoweringTier Tier,
    string Sizes,
    string OperatorForms,
    string IntrinsicForm,
    string SugarForms);

/// <summary>The lowering table: one row per <see cref="M68000.Family"/>, as data.</summary>
public static class LoweringTable
{
    public static ImmutableArray<LoweringRow> Rows { get; } = Build();

    public static int Count => Rows.Length;

    public static LoweringRow? Row(M68000.Family family) => Rows[(int)family].Family == family ? Rows[(int)family] : null;

    static ImmutableArray<LoweringRow> Build()
    {
        LoweringRow R(M68000.Family family, string mnemonic, LoweringTier tier, string sizes,
                      string operators, string intrinsic, string sugar = "—") =>
            new(family, mnemonic, tier, sizes, operators, intrinsic, sugar);

        return ImmutableArray.Create(
            R(M68000.Family.Move, "move", LoweringTier.Operator, "b/w/l",
                "dst = src; (Dn or memory destination; source a register, memory lvalue or constant; the alias or cast pins the size; an s8 constant to a Dn is moveq, so a sized immediate move is the intrinsic)",
                "move_b/move_w/move_l(src, dst)"),
            R(M68000.Family.Movea, "movea", LoweringTier.Operator, "w/l",
                "aN = src; (long: constant, register or memory; movea.w is the intrinsic)",
                "movea_w/movea_l(src, aN)"),
            R(M68000.Family.Moveq, "moveq", LoweringTier.Operator, "l",
                "dNl = c; (dNw = c and dNb = c parse to the same moveq; c in -128..127)",
                "moveq(c, dNl)"),
            R(M68000.Family.Movem, "movem", LoweringTier.Intrinsic, "w/l", "—",
                "movem_w_to/movem_w_from/movem_l_to/movem_l_from(mask, ea)"),
            R(M68000.Family.Movep, "movep", LoweringTier.Intrinsic, "w/l", "—",
                "movep_w/movep_l(dreg, d16(aN)) or (d16(aN), dreg)"),
            R(M68000.Family.Lea, "lea", LoweringTier.Intrinsic, "l", "—", "lea(addr, aN)"),
            R(M68000.Family.Pea, "pea", LoweringTier.Intrinsic, "l", "—", "pea(addr)"),
            R(M68000.Family.Exg, "exg", LoweringTier.Intrinsic, "l", "—", "exg(reg, reg)"),
            R(M68000.Family.Swap, "swap", LoweringTier.Intrinsic, "l", "—", "swap(dNl)"),
            R(M68000.Family.Link, "link", LoweringTier.Intrinsic, "w", "—", "link(aN, disp)"),
            R(M68000.Family.Unlk, "unlk", LoweringTier.Intrinsic, "l", "—", "unlk(aN)"),
            R(M68000.Family.MoveFromSr, "move_from_sr", LoweringTier.Intrinsic, "w", "—", "move_from_sr(ea)"),
            R(M68000.Family.MoveToSr, "move_to_sr", LoweringTier.Intrinsic, "w", "—", "move_to_sr(ea)"),
            R(M68000.Family.MoveToCcr, "move_to_ccr", LoweringTier.Intrinsic, "w", "—", "move_to_ccr(ea)"),
            R(M68000.Family.MoveUsp, "move_usp", LoweringTier.Intrinsic, "l", "—",
                "move_to_usp(aN) / move_from_usp(aN)"),
            R(M68000.Family.Andi, "andi", LoweringTier.Operator, "b/w/l",
                "dst &= c; (data register or memory; sr/ccr is the intrinsic andi_w(c, ccr))",
                "andi_b/andi_w/andi_l(c, ea|sr|ccr)"),
            R(M68000.Family.Ori, "ori", LoweringTier.Operator, "b/w/l",
                "dst |= c; (data register or memory; sr/ccr is the intrinsic ori_w(c, ccr))", "ori_b/ori_w/ori_l(c, ea|sr|ccr)"),
            R(M68000.Family.Eori, "eori", LoweringTier.Operator, "b/w/l",
                "dst ^= c; (data register or memory; sr/ccr is the intrinsic eori_w(c, ccr))", "eori_b/eori_w/eori_l(c, ea|sr|ccr)"),
            R(M68000.Family.Add, "add", LoweringTier.Operator, "b/w/l",
                "dst += src; (data register or memory destination)",
                "add_b/add_w/add_l(src, dst)"),
            R(M68000.Family.Adda, "adda", LoweringTier.Operator, "w/l",
                "aN += src; (long only: adda.w is the intrinsic)", "adda_w/adda_l(src, aN)"),
            R(M68000.Family.Addi, "addi", LoweringTier.Operator, "b/w/l",
                "dst += c; with c outside 1..8 (data register or memory; c in 1..8 is addq/subq and an addi with c in 1..8 is the intrinsic)",
                "addi_b/addi_w/addi_l(c, dst)"),
            R(M68000.Family.Addq, "addq", LoweringTier.Operator, "b/w/l",
                "dst += c; dst++; with c in 1..8 (data register or memory; on aN long only, the word form is the intrinsic)", "addq_b/addq_w/addq_l(c, dst)"),
            R(M68000.Family.Addx, "addx", LoweringTier.Intrinsic, "b/w/l", "—", "addx_b/addx_w(src, dst)"),
            R(M68000.Family.Sub, "sub", LoweringTier.Operator, "b/w/l",
                "dst -= src; (data register or memory destination)", "sub_b/sub_w/sub_l(src, dst)"),
            R(M68000.Family.Suba, "suba", LoweringTier.Operator, "w/l", "aN -= src; (long only: suba.w is the intrinsic)", "suba_w/suba_l(src, aN)"),
            R(M68000.Family.Subi, "subi", LoweringTier.Operator, "b/w/l",
                "dst -= c; with c outside 1..8 (data register or memory; c in 1..8 is subq and a subi with c in 1..8 is the intrinsic)", "subi_b/subi_w/subi_l(c, dst)"),
            R(M68000.Family.Subq, "subq", LoweringTier.Operator, "b/w/l",
                "dst -= c; dst--; with c in 1..8 (data register or memory; on aN long only, the word form is the intrinsic)", "subq_b/subq_w/subq_l(c, dst)"),
            R(M68000.Family.Subx, "subx", LoweringTier.Intrinsic, "b/w/l", "—", "subx_b/subx_w(src, dst)"),
            R(M68000.Family.Cmp, "cmp", LoweringTier.Intrinsic, "b/w/l", "—", "cmp_b/cmp_w/cmp_l(src, dst)"),
            R(M68000.Family.Cmpa, "cmpa", LoweringTier.Intrinsic, "w/l", "—", "cmpa_w/cmpa_l(src, aN)"),
            R(M68000.Family.Cmpi, "cmpi", LoweringTier.Intrinsic, "b/w/l", "—", "cmpi_b/cmpi_w/cmpi_l(c, dst)"),
            R(M68000.Family.Cmpm, "cmpm", LoweringTier.Intrinsic, "b/w/l", "—", "cmpm_b/cmpm_w/cmpm_l(src, dst)"),
            R(M68000.Family.Neg, "neg", LoweringTier.Intrinsic, "b/w/l", "—", "neg_b/neg_w/neg_l(ea)"),
            R(M68000.Family.Negx, "negx", LoweringTier.Intrinsic, "b/w/l", "—", "negx_b/negx_w/negx_l(ea)"),
            R(M68000.Family.Clr, "clr", LoweringTier.Intrinsic, "b/w/l", "—", "clr_b/clr_w/clr_l(ea)"),
            R(M68000.Family.Ext, "ext", LoweringTier.Intrinsic, "w/l", "—", "ext_w(dNw) / ext_l(dNl)"),
            R(M68000.Family.Mulu, "mulu", LoweringTier.Intrinsic, "w", "—", "mulu_w(ea, dNw)"),
            R(M68000.Family.Muls, "muls", LoweringTier.Intrinsic, "w", "—", "muls_w(ea, dNw)"),
            R(M68000.Family.Divu, "divu", LoweringTier.Intrinsic, "w", "—", "divu_w(ea, dNw)"),
            R(M68000.Family.Divs, "divs", LoweringTier.Intrinsic, "w", "—", "divs_w(ea, dNw)"),
            R(M68000.Family.Abcd, "abcd", LoweringTier.Intrinsic, "b", "—", "abcd(src, dst)"),
            R(M68000.Family.Sbcd, "sbcd", LoweringTier.Intrinsic, "b", "—", "sbcd(src, dst)"),
            R(M68000.Family.Nbcd, "nbcd", LoweringTier.Intrinsic, "b", "—", "nbcd(ea)"),
            R(M68000.Family.And, "and", LoweringTier.Operator, "b/w/l",
                "dst &= src; (data register or memory destination)", "and_b/and_w/and_l(src, dst)"),
            R(M68000.Family.Or, "or", LoweringTier.Operator, "b/w/l",
                "dst |= src; (data register or memory destination)", "or_b/or_w/or_l(src, dst)"),
            R(M68000.Family.Eor, "eor", LoweringTier.Operator, "b/w/l",
                "dst ^= src; (data register or memory destination)", "eor_b/eor_w/eor_l(src, dst)"),
            R(M68000.Family.Not, "not", LoweringTier.Intrinsic, "b/w/l", "—", "not_b/not_w/not_l(ea)"),
            R(M68000.Family.Tst, "tst", LoweringTier.Intrinsic, "b/w/l", "—", "tst_b/tst_w/tst_l(ea)"),
            R(M68000.Family.Tas, "tas", LoweringTier.Intrinsic, "b", "—", "tas(ea)"),
            R(M68000.Family.Asl, "asl", LoweringTier.Operator, "b/w/l",
                "*(s16*)(ea) <<= 1; (signed memory, word only; a data-register asl is the intrinsic)", "asl_b/asl_w/asl_l(count, dN) or asl_w(ea)"),
            R(M68000.Family.Asr, "asr", LoweringTier.Operator, "b/w/l",
                "*(s16*)(ea) >>= 1; (signed memory, word only; a data-register asr is the intrinsic)", "asr_b/asr_w/asr_l(count, dN) or asr_w(ea)"),
            R(M68000.Family.Lsl, "lsl", LoweringTier.Operator, "b/w/l",
                "dN <<= c; dN <<= dM; *(u16*)(ea) <<= 1;", "lsl_b/lsl_w/lsl_l(count, dN) or lsl_w(ea)"),
            R(M68000.Family.Lsr, "lsr", LoweringTier.Operator, "b/w/l",
                "dN >>= c; dN >>= dM; *(u16*)(ea) >>= 1;", "lsr_b/lsr_w/lsr_l(count, dN) or lsr_w(ea)"),
            R(M68000.Family.Rol, "rol", LoweringTier.Intrinsic, "b/w/l", "—",
                "rol_b/rol_w/rol_l(count, dN) or rol_w(ea)"),
            R(M68000.Family.Ror, "ror", LoweringTier.Intrinsic, "b/w/l", "—",
                "ror_b/ror_w/ror_l(count, dN) or ror_w(ea)"),
            R(M68000.Family.Roxl, "roxl", LoweringTier.Intrinsic, "b/w/l", "—",
                "roxl_b/roxl_w/roxl_l(count, dN) or roxl_w(ea)"),
            R(M68000.Family.Roxr, "roxr", LoweringTier.Intrinsic, "b/w/l", "—",
                "roxr_b/roxr_w/roxr_l(count, dN) or roxr_w(ea)"),
            R(M68000.Family.Btst, "btst", LoweringTier.Intrinsic, "b/l", "—", "btst(bit, ea)"),
            R(M68000.Family.Bchg, "bchg", LoweringTier.Intrinsic, "b/l", "—", "bchg(bit, ea)"),
            R(M68000.Family.Bclr, "bclr", LoweringTier.Intrinsic, "b/l", "—", "bclr(bit, ea)"),
            R(M68000.Family.Bset, "bset", LoweringTier.Intrinsic, "b/l", "—", "bset(bit, ea)"),
            R(M68000.Family.Bcc, "bcc", LoweringTier.Sugar, "s/w", "—", "b<cc>_s(label) / b<cc>_w(label)",
                "if (cc) goto L;  if (cc) { A }  if (cc) { A } else { B }  while (cc) { A }  do { A } while (cc);  for (init; cc; step) { A } (word-form branches)"),
            R(M68000.Family.Bra, "bra", LoweringTier.Sugar, "s/w", "—", "bra_s(label) / bra_w(label)",
                "goto L; (bra.w)"),
            R(M68000.Family.Bsr, "bsr", LoweringTier.Intrinsic, "s/w", "—", "bsr_s(label) / bsr_w(label)"),
            R(M68000.Family.Dbcc, "dbcc", LoweringTier.Intrinsic, "w", "—", "db<cc>(dNw, label)"),
            R(M68000.Family.Scc, "scc", LoweringTier.Intrinsic, "b", "—", "s<cc>(ea)"),
            R(M68000.Family.Jmp, "jmp", LoweringTier.Intrinsic, "l", "—", "jmp(addr)"),
            R(M68000.Family.Jsr, "jsr", LoweringTier.Intrinsic, "l", "—", "jsr(addr)"),
            R(M68000.Family.Rts, "rts", LoweringTier.Intrinsic, "l", "—", "rts()"),
            R(M68000.Family.Rtr, "rtr", LoweringTier.Intrinsic, "l", "—", "rtr()"),
            R(M68000.Family.Rte, "rte", LoweringTier.Intrinsic, "l", "—", "rte()"),
            R(M68000.Family.Trap, "trap", LoweringTier.Intrinsic, "w", "—", "trap(n) / trap(n, selector)"),
            R(M68000.Family.Trapv, "trapv", LoweringTier.Intrinsic, "w", "—", "trapv()"),
            R(M68000.Family.Chk, "chk", LoweringTier.Intrinsic, "w", "—", "chk_w(ea, dNw)"),
            R(M68000.Family.Nop, "nop", LoweringTier.Intrinsic, "w", "—", "nop()"),
            R(M68000.Family.Stop, "stop", LoweringTier.Intrinsic, "w", "—", "stop(imm)"),
            R(M68000.Family.Reset, "reset", LoweringTier.Intrinsic, "w", "—", "reset()"),
            R(M68000.Family.Illegal, "illegal", LoweringTier.Refused, "—", "—", "— (no spelling: vector 4)"));
    }
}
