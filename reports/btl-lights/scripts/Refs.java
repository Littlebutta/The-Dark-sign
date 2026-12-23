// Finds code that refers to given data: strings (ASCII and UTF-16LE) or addresses, by scanning the executable
// sections for RIP-relative displacements that land on them (no auto-analysis needed). Decompiles each referring
// function (start from .pdata) into <out>/refs/<rva>.c and lists the hits in <out>/refs.txt.
// Script args: <out dir> <item>+ where item = str:<text> (exact text, both encodings, every occurrence)
//                                        or rva:<hex>  (a data RVA, e.g. 0x47F67C8)
// Credit: technique only (RIP-relative xref scan); no community code used.
import ghidra.app.cmd.disassemble.DisassembleCommand;
import ghidra.app.cmd.function.CreateFunctionCmd;
import ghidra.app.decompiler.DecompInterface;
import ghidra.app.decompiler.DecompileResults;
import ghidra.app.script.GhidraScript;
import ghidra.program.model.address.Address;
import ghidra.program.model.listing.Function;
import ghidra.program.model.mem.MemoryBlock;
import java.io.File;
import java.io.PrintWriter;
import java.nio.ByteBuffer;
import java.nio.ByteOrder;
import java.nio.charset.StandardCharsets;
import java.util.*;

public class Refs extends GhidraScript {
    long base;
    int[] pdBegin, pdEnd, pdUnwind;

    void readPdata() throws Exception {
        MemoryBlock b = currentProgram.getMemory().getBlock(".pdata");
        int n = (int) (b.getSize() / 12);
        byte[] buf = new byte[n * 12];
        b.getBytes(b.getStart(), buf);
        pdBegin = new int[n]; pdEnd = new int[n]; pdUnwind = new int[n];
        ByteBuffer bb = ByteBuffer.wrap(buf).order(ByteOrder.LITTLE_ENDIAN);
        for (int i = 0; i < n; i++) { pdBegin[i] = bb.getInt(); pdEnd[i] = bb.getInt(); pdUnwind[i] = bb.getInt(); }
    }

    long startOf(long rva) throws Exception {
        int lo = 0, hi = pdBegin.length - 1, at = -1;
        while (lo <= hi) { int m = (lo + hi) >>> 1; if ((pdBegin[m] & 0xFFFFFFFFL) <= rva) { at = m; lo = m + 1; } else hi = m - 1; }
        if (at < 0 || rva >= (pdEnd[at] & 0xFFFFFFFFL)) return -1;
        long begin = pdBegin[at] & 0xFFFFFFFFL, unwind = pdUnwind[at] & 0xFFFFFFFFL;
        for (int guard = 0; guard < 16; guard++) {
            Address ua = toAddr(base + unwind);
            int b0 = getByte(ua) & 0xFF, count = getByte(ua.add(2)) & 0xFF;
            if (((b0 >> 3) & 0x4) == 0) break;
            Address chained = ua.add(4 + 2 * ((count + 1) & ~1));
            begin = getInt(chained) & 0xFFFFFFFFL;
            unwind = getInt(chained.add(8)) & 0xFFFFFFFFL;
        }
        return begin;
    }

    Function fn(long rva) {
        Address a = toAddr(base + rva);
        Function f = getFunctionAt(a);
        if (f != null) return f;
        new DisassembleCommand(a, null, true).applyTo(currentProgram, monitor);
        new CreateFunctionCmd(a).applyTo(currentProgram, monitor);
        return getFunctionAt(a);
    }

    static List<Integer> find(byte[] hay, byte[] needle) {
        List<Integer> out = new ArrayList<>();
        outer:
        for (int i = 0; i + needle.length <= hay.length; i++) {
            for (int j = 0; j < needle.length; j++) if (hay[i + j] != needle[j]) continue outer;
            out.add(i);
        }
        return out;
    }

    @Override
    public void run() throws Exception {
        String[] args = getScriptArgs();
        File out = new File(args[0]), refDir = new File(out, "refs");
        refDir.mkdirs();
        base = currentProgram.getImageBase().getOffset();
        readPdata();
        // targets: rva -> label
        Map<Long, String> targets = new LinkedHashMap<>();
        List<MemoryBlock> blocks = new ArrayList<>();
        for (MemoryBlock b : currentProgram.getMemory().getBlocks()) if (b.isInitialized()) blocks.add(b);
        for (int k = 1; k < args.length; k++) {
            String it = args[k];
            if (it.startsWith("rva:")) { targets.put(Long.decode(it.substring(4)), it); continue; }
            String text = it.substring(4);
            byte[][] forms = { text.getBytes(StandardCharsets.US_ASCII), text.getBytes(StandardCharsets.UTF_16LE) };
            for (MemoryBlock b : blocks) {
                if (b.isExecute()) continue;
                byte[] buf = new byte[(int) b.getSize()];
                b.getBytes(b.getStart(), buf);
                for (int f = 0; f < 2; f++)
                    for (int at : find(buf, forms[f])) {
                        // report the whole string the hit sits in (back to the previous NUL)
                        int s = at, w = f == 0 ? 1 : 2;
                        while (s - w >= 0 && (w == 1 ? buf[s - 1] != 0 : (buf[s - 2] != 0 || buf[s - 1] != 0))) s -= w;
                        int e = at;
                        while (e + w <= buf.length && (w == 1 ? buf[e] != 0 : (buf[e] != 0 || buf[e + 1] != 0))) e += w;
                        String whole = new String(buf, s, e - s, f == 0 ? StandardCharsets.US_ASCII : StandardCharsets.UTF_16LE);
                        long rva = b.getStart().getOffset() - base + s;
                        targets.put(rva, (f == 0 ? "ascii " : "utf16 ") + '"' + whole + '"');
                    }
            }
        }
        DecompInterface decomp = new DecompInterface();
        decomp.openProgram(currentProgram);
        Set<Long> written = new HashSet<>();
        try (PrintWriter rep = new PrintWriter(new File(out, "refs.txt"))) {
            rep.println("targets: " + targets.size());
            Map<Long, List<Long>> hits = new TreeMap<>();
            for (MemoryBlock b : blocks) {
                if (!b.isExecute()) continue;
                long start = b.getStart().getOffset() - base;
                byte[] buf = new byte[(int) b.getSize()];
                b.getBytes(b.getStart(), buf);
                ByteBuffer bb = ByteBuffer.wrap(buf).order(ByteOrder.LITTLE_ENDIAN);
                for (int i = 0; i + 4 <= buf.length; i++) {
                    long disp = bb.getInt(i);
                    for (int extra = 4; extra <= 5; extra++) { // disp32 ends the instruction, or one imm8 follows
                        long t = start + i + extra + disp;
                        if (targets.containsKey(t)) hits.computeIfAbsent(t, x -> new ArrayList<>()).add(start + i);
                    }
                }
            }
            for (var e : targets.entrySet()) {
                List<Long> sites = hits.getOrDefault(e.getKey(), List.of());
                rep.println(String.format("0x%X %s: %d code refs", e.getKey(), e.getValue(), sites.size()));
                int shown = 0;
                for (long site : sites) {
                    long fs = startOf(site);
                    rep.println(String.format("    site 0x%X in function 0x%X", site, fs));
                    if (fs < 0 || shown++ >= 60 || !written.add(fs)) continue;
                    Function f = fn(fs);
                    if (f == null) continue;
                    DecompileResults r = decomp.decompileFunction(f, 180, monitor);
                    try (PrintWriter w = new PrintWriter(new File(refDir, String.format("0x%X.c", fs)))) {
                        w.println(String.format("// 0x%X refers to %s at site 0x%X", fs, e.getValue(), site));
                        w.println(r.decompileCompleted() ? r.getDecompiledFunction().getC() : "// decompile failed: " + r.getErrorMessage());
                    }
                }
            }
        }
        println("refs done: " + written.size() + " functions");
    }
}
