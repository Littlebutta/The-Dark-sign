// Decompiles functions around a set of roots: each root, its callees down to a depth, and its callers up to a depth.
// Works without auto-analysis: functions are disassembled and created on demand; callers are found by scanning the
// executable sections for direct CALL/JMP rel32 instructions (E8/E9) that land on the function's start.
// Script args: <out dir> <root rva list, comma separated> <callee depth> <caller depth>
// Writes <out>/<rva>.c per function and <out>/tree.txt (who calls whom, by RVA).
import ghidra.app.cmd.disassemble.DisassembleCommand;
import ghidra.app.cmd.function.CreateFunctionCmd;
import ghidra.app.decompiler.DecompInterface;
import ghidra.app.decompiler.DecompileResults;
import ghidra.app.script.GhidraScript;
import ghidra.program.model.address.Address;
import ghidra.program.model.listing.Function;
import ghidra.program.model.listing.Instruction;
import ghidra.program.model.mem.MemoryBlock;
import ghidra.program.model.pcode.PcodeOp;
import ghidra.program.model.pcode.PcodeOpAST;
import java.io.File;
import java.io.PrintWriter;
import java.util.*;

public class CallTree extends GhidraScript {
    long base;
    DecompInterface decomp;
    File outDir;
    Map<Long, List<Long>> callSites = null; // target rva -> call site rvas (filled lazily)
    Set<Long> done = new HashSet<>();
    PrintWriter tree;

    Function fn(long rva) {
        Address a = toAddr(base + rva);
        Function f = getFunctionAt(a);
        if (f != null) return f;
        new DisassembleCommand(a, null, true).applyTo(currentProgram, monitor);
        new CreateFunctionCmd(a).applyTo(currentProgram, monitor);
        return getFunctionAt(a);
    }

    long rvaOf(Function f) { return f.getEntryPoint().getOffset() - base; }

    void write(Function f, String why) throws Exception {
        long rva = rvaOf(f);
        if (!done.add(rva)) return;
        try (PrintWriter w = new PrintWriter(new File(outDir, String.format("0x%X.c", rva)))) {
            DecompileResults r = dec(f);
            w.println(String.format("// 0x%X (%s) %s", rva, f.getName(), why));
            w.println(r.decompileCompleted() ? r.getDecompiledFunction().getC() : "// decompile failed: " + r.getErrorMessage());
        }
    }

    Map<Long, DecompileResults> results = new HashMap<>();

    DecompileResults dec(Function f) {
        return results.computeIfAbsent(rvaOf(f), k -> decomp.decompileFunction(f, 180, monitor));
    }

    /** Direct callees, from the decompiled function's CALL ops (Ghidra's own body may stop early without analysis). */
    List<Long> callees(Function f) {
        List<Long> out = new ArrayList<>();
        DecompileResults r = dec(f);
        if (r == null || r.getHighFunction() == null) return out;
        Iterator<PcodeOpAST> ops = r.getHighFunction().getPcodeOps();
        while (ops.hasNext()) {
            PcodeOpAST op = ops.next();
            if (op.getOpcode() != PcodeOp.CALL) continue;
            Address t = op.getInput(0).getAddress();
            long rv = t.getOffset() - base;
            if (!out.contains(rv)) out.add(rv);
        }
        return out;
    }

    void scanCalls() throws Exception {
        callSites = new HashMap<>();
        for (MemoryBlock b : currentProgram.getMemory().getBlocks()) {
            if (!b.isExecute() || !b.isInitialized()) continue;
            long start = b.getStart().getOffset(), size = b.getSize();
            byte[] buf = new byte[(int) size];
            b.getBytes(b.getStart(), buf);
            for (int i = 0; i + 5 <= buf.length; i++) {
                int op = buf[i] & 0xFF;
                if (op != 0xE8 && op != 0xE9) continue;
                int rel = (buf[i + 1] & 0xFF) | (buf[i + 2] & 0xFF) << 8 | (buf[i + 3] & 0xFF) << 16 | (buf[i + 4] & 0xFF) << 24;
                long site = start + i, target = site + 5 + rel;
                callSites.computeIfAbsent(target - base, k -> new ArrayList<>()).add(site - base);
            }
        }
    }

    void down(Function f, int depth, String indent) throws Exception {
        if (f == null || depth < 0) return;
        write(f, "callee");
        if (depth == 0) return;
        for (long c : callees(f)) {
            tree.println(String.format("%s0x%X calls 0x%X", indent, rvaOf(f), c));
            Function g = fn(c);
            if (g != null && !done.contains(rvaOf(g))) down(g, depth - 1, indent + "  ");
        }
    }

    // .pdata (x64 exception directory): RUNTIME_FUNCTION {begin, end, unwind} RVAs, sorted by begin.
    int[] pdBegin, pdEnd, pdUnwind;

    int u32(Address a) throws Exception { return getInt(a); }

    void readPdata() throws Exception {
        MemoryBlock b = currentProgram.getMemory().getBlock(".pdata");
        int n = (int) (b.getSize() / 12);
        byte[] buf = new byte[n * 12];
        b.getBytes(b.getStart(), buf);
        pdBegin = new int[n]; pdEnd = new int[n]; pdUnwind = new int[n];
        java.nio.ByteBuffer bb = java.nio.ByteBuffer.wrap(buf).order(java.nio.ByteOrder.LITTLE_ENDIAN);
        for (int i = 0; i < n; i++) { pdBegin[i] = bb.getInt(); pdEnd[i] = bb.getInt(); pdUnwind[i] = bb.getInt(); }
    }

    /** The start RVA of the function holding a code RVA: its .pdata entry, following chained unwind info to the primary entry. */
    long startOf(long rva) throws Exception {
        if (pdBegin == null) readPdata();
        int lo = 0, hi = pdBegin.length - 1, at = -1;
        while (lo <= hi) { int m = (lo + hi) >>> 1; if ((pdBegin[m] & 0xFFFFFFFFL) <= rva) { at = m; lo = m + 1; } else hi = m - 1; }
        if (at < 0 || rva >= (pdEnd[at] & 0xFFFFFFFFL)) return -1;
        long begin = pdBegin[at] & 0xFFFFFFFFL, unwind = pdUnwind[at] & 0xFFFFFFFFL;
        for (int guard = 0; guard < 16; guard++) {
            Address ua = toAddr(base + unwind);
            int b0 = getByte(ua) & 0xFF, count = getByte(ua.add(2)) & 0xFF;
            if (((b0 >> 3) & 0x4) == 0) break; // not chained
            Address chained = ua.add(4 + 2 * ((count + 1) & ~1));
            begin = getInt(chained) & 0xFFFFFFFFL;
            unwind = getInt(chained.add(8)) & 0xFFFFFFFFL;
        }
        return begin;
    }

    void up(Function f, int depth, String indent) throws Exception {
        if (f == null || depth <= 0) return;
        if (callSites == null) scanCalls();
        List<Long> sites = callSites.getOrDefault(rvaOf(f), List.of());
        if (sites.size() > 40) { tree.println(String.format("%s0x%X has %d call sites; not followed up", indent, rvaOf(f), sites.size())); return; }
        for (long s : sites) {
            long start = startOf(s);
            Function caller = start >= 0 ? fn(start) : null;
            if (caller != null && !(s >= rvaOf(caller) && caller.getBody().contains(toAddr(base + s)))) {
                // the created function may not reach the site (jump tables, tails): keep it, note it
                tree.println(String.format("%s(note: site 0x%X lies outside the body Ghidra made for 0x%X)", indent, s, start));
            }
            if (caller == null) {
                // find the start: disassemble at the site, then walk back is unreliable; report the site only
                tree.println(String.format("%s0x%X is called from site 0x%X (no function known there)", indent, rvaOf(f), s));
                continue;
            }
            tree.println(String.format("%s0x%X is called by 0x%X (site 0x%X)", indent, rvaOf(f), rvaOf(caller), s));
            write(caller, String.format("caller of 0x%X", rvaOf(f)));
            up(caller, depth - 1, indent + "  ");
        }
    }

    @Override
    public void run() throws Exception {
        String[] args = getScriptArgs();
        outDir = new File(args[0]);
        outDir.mkdirs();
        base = currentProgram.getImageBase().getOffset();
        decomp = new DecompInterface();
        decomp.openProgram(currentProgram);
        int calleeDepth = Integer.parseInt(args[2]), callerDepth = Integer.parseInt(args[3]);
        try (PrintWriter t = new PrintWriter(new File(outDir, "tree.txt"))) {
            tree = t;
            for (String s : args[1].split("[,;+]")) {
                long rva = Long.decode(s.trim());
                Function f = fn(rva);
                tree.println(String.format("== root 0x%X", rva));
                if (f == null) { tree.println("could not create a function"); continue; }
                down(f, calleeDepth, "  ");
                up(f, callerDepth, "  ");
            }
        }
        println("wrote " + done.size() + " functions");
    }
}
