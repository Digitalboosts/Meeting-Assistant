import { requireUser } from "@/lib/auth";
import { handle, json, fail } from "@/lib/http";

export const runtime = "nodejs";
export const maxDuration = 30;

const MAX_BYTES = 10 * 1024 * 1024;

// Extract plain text from an uploaded resume/JD (PDF, DOCX or TXT). Nothing is stored
// here — the text is returned to the browser, which puts it in the editable box.
export const POST = handle(async (req: Request) => {
  await requireUser();

  const form = await req.formData().catch(() => null);
  const file = form?.get("file");
  if (!(file instanceof File)) return fail("No file uploaded.");
  if (file.size > MAX_BYTES) return fail("File too large (max 10 MB).");

  const name = file.name.toLowerCase();
  const buf = Buffer.from(await file.arrayBuffer());

  try {
    if (name.endsWith(".txt")) {
      return json({ text: buf.toString("utf8").trim(), kind: "txt" });
    }
    if (name.endsWith(".docx")) {
      const mammoth = (await import("mammoth")).default;
      const { value } = await mammoth.extractRawText({ buffer: buf });
      return json({ text: value.trim(), kind: "docx" });
    }
    if (name.endsWith(".pdf")) {
      // pdfjs-dist 3.x legacy build: runs on Node 20 without a worker and without
      // the modern-JS globals (Iterator / Promise.withResolvers) that newer builds need.
      const ns: any = await import("pdfjs-dist/legacy/build/pdf.js");
      const pdfjs = ns.getDocument ? ns : ns.default;
      const doc = await pdfjs.getDocument({
        data: new Uint8Array(buf),
        useWorkerFetch: false,
        isEvalSupported: false,
        useSystemFonts: true,
      }).promise;
      let out = "";
      for (let i = 1; i <= doc.numPages; i++) {
        const tc = await (await doc.getPage(i)).getTextContent();
        out += tc.items.map((it: any) => ("str" in it ? it.str : "")).join(" ") + "\n";
      }
      out = out.trim();
      if (!out) return fail("This PDF has no extractable text (scanned/image-only). Paste the text instead.", 422);
      return json({ text: out, kind: "pdf" });
    }
    return fail("Unsupported file type. Upload a PDF, DOCX or TXT.");
  } catch {
    return fail("Could not read that file. It may be corrupt or password-protected.", 422);
  }
});
