import { useEffect, useRef, useState } from "react";
import { ScanLine } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Modal } from "@/components/ui/dialogs";
import { Input } from "@/components/ui/input";

interface Detector { detect(source: HTMLVideoElement): Promise<{ rawValue: string }[]> }
declare global {
  interface Window { BarcodeDetector?: new (options?: { formats?: string[] }) => Detector }
}

/**
 * Reads a barcode or QR code with the device camera where the browser supports BarcodeDetector
 * (Chrome, Edge, Android). Elsewhere the code can be typed or sent by a USB scanner acting as a keyboard.
 */
export function ScanButton({ onCode, label = "Scan" }: { onCode: (code: string) => void; label?: string }) {
  const [open, setOpen] = useState(false);
  return (
    <>
      <Button type="button" variant="outline" size="sm" onClick={() => setOpen(true)}><ScanLine />{label}</Button>
      {open && <ScanDialog onClose={() => setOpen(false)} onCode={onCode} />}
    </>
  );
}

function ScanDialog({ onClose, onCode }: { onClose: () => void; onCode: (code: string) => void }) {
  const video = useRef<HTMLVideoElement>(null);
  const [manual, setManual] = useState("");
  const [note, setNote] = useState<string | null>(null);
  const [last, setLast] = useState<string | null>(null);

  useEffect(() => {
    if (!window.BarcodeDetector || !navigator.mediaDevices?.getUserMedia) {
      setNote("This browser cannot read codes from the camera. Type the code or use a USB scanner.");
      return;
    }
    let stream: MediaStream | null = null;
    let stopped = false;
    let lastCode = "";
    const detector = new window.BarcodeDetector({ formats: ["code_128", "ean_13", "ean_8", "qr_code", "code_39"] });
    navigator.mediaDevices
      .getUserMedia({ video: { facingMode: "environment" } })
      .then(async (s) => {
        stream = s;
        if (!video.current) return;
        video.current.srcObject = s;
        await video.current.play();
        const tick = async () => {
          if (stopped || !video.current) return;
          const codes = await detector.detect(video.current).catch(() => []);
          const code = codes[0]?.rawValue;
          if (code && code !== lastCode) {
            lastCode = code;
            setLast(code);
            onCode(code);
            window.setTimeout(() => { lastCode = ""; }, 1500);
          }
          window.setTimeout(tick, 250);
        };
        void tick();
      })
      .catch(() => setNote("Camera access was refused. Type the code instead."));
    return () => {
      stopped = true;
      stream?.getTracks().forEach((t) => t.stop());
    };
  }, [onCode]);

  return (
    <Modal open onClose={onClose} title="Scan code" description="Each read adds one unit. Close the window when you are done.">
      <div className="space-y-3">
        {note ? <p className="rounded-md bg-muted px-3 py-2 text-xs text-muted-foreground">{note}</p> : <video ref={video} className="aspect-video w-full rounded-md bg-black" muted playsInline />}
        {last && <p className="text-xs">Last read: <span className="num font-medium">{last}</span></p>}
        <form
          className="flex gap-2"
          onSubmit={(e) => {
            e.preventDefault();
            if (!manual.trim()) return;
            setLast(manual.trim());
            onCode(manual.trim());
            setManual("");
          }}
        >
          <Input aria-label="Code" autoFocus placeholder="Product code" value={manual} onChange={(e) => setManual(e.target.value)} />
          <Button type="submit" variant="outline">Add</Button>
        </form>
      </div>
    </Modal>
  );
}
