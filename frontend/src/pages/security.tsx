import { useCallback, useEffect, useState, type FormEvent } from "react";
import { ShieldCheck } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Card, CardHeader } from "@/components/ui/card";
import { Input } from "@/components/ui/input";
import { ErrorNote, PageHeader, StatusBadge, toast } from "@/components/ui/kit";
import { Label } from "@/components/ui/label";
import { useAuth } from "@/hooks/use-auth";
import { LIVE } from "@/lib/mode";
import { getSupabase } from "@/lib/supabase";

interface Factor { id: string; friendly_name?: string; status: string; created_at: string }

/** Shown after the password step when the account has an authenticator app. */
export function MfaChallengePage() {
  const { verifyMfa, signOut } = useAuth();
  const [code, setCode] = useState("");
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  async function handleSubmit(event: FormEvent) {
    event.preventDefault();
    setBusy(true);
    setError(null);
    try {
      await verifyMfa(code.trim());
    } catch (err) {
      setError(err instanceof Error ? err.message : "The code could not be checked.");
    } finally {
      setBusy(false);
    }
  }

  return (
    <div className="flex h-full items-center justify-center p-6">
      <form onSubmit={handleSubmit} className="w-full max-w-sm space-y-4">
        <ShieldCheck className="size-8 text-primary" aria-hidden />
        <h1 className="text-xl font-semibold">Two-step verification</h1>
        <p className="text-[13px] text-muted-foreground">Enter the 6-digit code from your authenticator app.</p>
        {error && <ErrorNote>{error}</ErrorNote>}
        <div className="space-y-1">
          <Label htmlFor="mfa-code" className="text-xs">Code</Label>
          <Input id="mfa-code" inputMode="numeric" autoComplete="one-time-code" pattern="[0-9]{6}" maxLength={6} required autoFocus value={code} onChange={(e) => setCode(e.target.value.replace(/\D/g, ""))} />
        </div>
        <div className="flex gap-2">
          <Button type="submit" className="flex-1" disabled={busy || code.length !== 6}>{busy ? "Checking…" : "Verify"}</Button>
          <Button type="button" variant="outline" onClick={() => void signOut()}>Sign out</Button>
        </div>
      </form>
    </div>
  );
}

/** Lets a signed-in user add or remove an authenticator app (TOTP) through Supabase Auth. */
export function SecurityPage() {
  const [factors, setFactors] = useState<Factor[]>([]);
  const [enrolling, setEnrolling] = useState<{ id: string; qr: string; secret: string } | null>(null);
  const [code, setCode] = useState("");
  const [error, setError] = useState<string | null>(null);

  const load = useCallback(async () => {
    if (!LIVE) return;
    const { data, error: listError } = await (await getSupabase()).auth.mfa.listFactors();
    if (listError) setError(listError.message);
    else setFactors(data.totp as Factor[]);
  }, []);
  useEffect(() => { void load(); }, [load]);

  async function start() {
    setError(null);
    const supabase = await getSupabase();
    // An unfinished enrolment blocks a new one with the same name, so it is removed first.
    for (const f of factors.filter((x) => x.status !== "verified")) await supabase.auth.mfa.unenroll({ factorId: f.id });
    const { data, error: enrollError } = await supabase.auth.mfa.enroll({ factorType: "totp", friendlyName: `Authenticator ${new Date().toLocaleDateString("sv-SE")}` });
    if (enrollError) return setError(enrollError.message.includes("disabled") ? "Two-step verification is not enabled on the Supabase server (see supabase/config.toml)." : enrollError.message);
    setEnrolling({ id: data.id, qr: data.totp.qr_code, secret: data.totp.secret });
  }

  async function confirm(event: FormEvent) {
    event.preventDefault();
    if (!enrolling) return;
    const { error: verifyError } = await (await getSupabase()).auth.mfa.challengeAndVerify({ factorId: enrolling.id, code: code.trim() });
    if (verifyError) return setError("The code is not valid. Check the time on your phone and try again.");
    setEnrolling(null);
    setCode("");
    toast("Two-step verification is on. You will be asked for a code at sign-in.");
    void load();
  }

  async function remove(factor: Factor) {
    const { error: removeError } = await (await getSupabase()).auth.mfa.unenroll({ factorId: factor.id });
    if (removeError) return setError(removeError.message.includes("aal2") ? "Sign in again with your code before removing the authenticator." : removeError.message);
    toast("Authenticator removed.");
    void load();
  }

  const verified = factors.filter((f) => f.status === "verified");
  return (
    <>
      <PageHeader title="Account security" description="Two-step verification asks for a code from an authenticator app after the password." />
      {!LIVE ? (
        <Card><p className="p-4 text-[13px] text-muted-foreground">Demo mode has no real accounts. Two-step verification works in live mode with Supabase Auth.</p></Card>
      ) : (
        <Card>
          <CardHeader title="Authenticator app" description={verified.length ? "On" : "Off"} action={!enrolling && verified.length === 0 && <Button size="sm" onClick={() => void start()}>Turn on</Button>} />
          {error && <div className="px-4 pt-3"><ErrorNote>{error}</ErrorNote></div>}
          {verified.map((f) => (
            <div key={f.id} className="flex items-center gap-2 border-b px-4 py-2.5 text-[13px] last:border-b-0">
              <StatusBadge status="Active" />
              <span className="flex-1">{f.friendly_name ?? "Authenticator"}</span>
              <Button size="sm" variant="ghost" onClick={() => void remove(f)}>Remove</Button>
            </div>
          ))}
          {enrolling && (
            <form onSubmit={confirm} className="grid gap-4 p-4 sm:grid-cols-[180px_1fr]">
              <img src={enrolling.qr} alt="QR code for the authenticator app" className="size-44 rounded-md border bg-white p-2" />
              <div className="space-y-3 text-[13px]">
                <p>Scan the code with an authenticator app (Google Authenticator, Microsoft Authenticator, 1Password…), then enter the 6-digit code it shows.</p>
                <p className="text-xs text-muted-foreground">Cannot scan? Enter this key: <span className="num select-all">{enrolling.secret}</span></p>
                <div className="flex gap-2">
                  <Input aria-label="Code" inputMode="numeric" maxLength={6} className="w-32" value={code} onChange={(e) => setCode(e.target.value.replace(/\D/g, ""))} />
                  <Button type="submit" disabled={code.length !== 6}>Confirm</Button>
                  <Button type="button" variant="ghost" onClick={() => setEnrolling(null)}>Cancel</Button>
                </div>
              </div>
            </form>
          )}
        </Card>
      )}
    </>
  );
}
