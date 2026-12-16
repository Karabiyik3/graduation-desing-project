import { createContext, useCallback, useContext, useEffect, useMemo, useRef, useState, type ReactNode } from "react";
import { can as roleCan, type Permission } from "@/data/permissions";
import { loadLive, onLiveChange, permissionsOf } from "@/data/live";
import { PERSONAS } from "@/data/seed";
import { replaceDb, setActor } from "@/data/store";
import type { Actor, Role } from "@/data/types";
import { DATA_MODE, LIVE } from "@/lib/mode";
import { getSupabase } from "@/lib/supabase";

export { DATA_MODE };
const STORAGE_KEY = "atlas-demo-role";

interface AuthValue {
  /** Demo mode: the selected persona. Live mode: the user resolved from the ERP API /me response. */
  actor: Actor | null;
  liveEmail: string | null;
  /** In live mode, why ERP data could not be loaded even though a session exists. */
  liveError: string | null;
  loading: boolean;
  signInDemo: (role: Role) => void;
  signInLive: (email: string, password: string) => Promise<void>;
  signOut: () => Promise<void>;
  retry: () => void;
  /** Live mode: the account has two-step verification and this session still needs the code. */
  mfaRequired: boolean;
  verifyMfa: (code: string) => Promise<void>;
  can: (permission: Permission) => boolean;
}

const AuthContext = createContext<AuthValue | undefined>(undefined);

function restoreActor(): Actor | null {
  if (LIVE) return null;
  try {
    const role = sessionStorage.getItem(STORAGE_KEY) as Role | null;
    const persona = role ? PERSONAS[role] : undefined;
    if (persona) setActor(persona);
    return persona ?? null;
  } catch {
    return null;
  }
}

export function AuthProvider({ children }: { children: ReactNode }) {
  const [actor, setActorState] = useState<Actor | null>(restoreActor);
  const [livePermissions, setLivePermissions] = useState<Set<Permission>>(new Set());
  const [liveEmail, setLiveEmail] = useState<string | null>(null);
  const [liveError, setLiveError] = useState<string | null>(null);
  const [loading, setLoading] = useState(LIVE);
  const [mfaRequired, setMfaRequired] = useState(false);
  const loadedFor = useRef<string | null>(null);

  const loadErp = useCallback(async () => {
    try {
      const { me, actor: next, db } = await loadLive();
      setActor(next);
      replaceDb(db);
      setLivePermissions(permissionsOf(me));
      setActorState(next);
      setLiveError(null);
    } catch (error) {
      setActorState(null);
      setLiveError(error instanceof Error ? error.message : "ERP data could not be loaded.");
    }
  }, []);

  useEffect(() => {
    if (!LIVE) return;
    // After every live command, screen data is re-read from the API.
    onLiveChange(async () => {
      const { me, actor: next, db } = await loadLive();
      replaceDb(db);
      setLivePermissions(permissionsOf(me));
      setActorState(next);
    });
    let unsubscribe: (() => void) | undefined;
    const sync = async (email: string | null, userId: string | null) => {
      setLiveEmail(email);
      if (!userId) {
        loadedFor.current = null;
        setActorState(null);
        setLiveError(null);
        setMfaRequired(false);
        return;
      }
      // A verified authenticator means the session must reach aal2 before ERP data is loaded.
      const { data: level } = await (await getSupabase()).auth.mfa.getAuthenticatorAssuranceLevel();
      if (level && level.nextLevel === "aal2" && level.currentLevel !== "aal2") {
        loadedFor.current = null;
        setActorState(null);
        setMfaRequired(true);
        return;
      }
      setMfaRequired(false);
      if (loadedFor.current === userId) return;
      loadedFor.current = userId;
      setLoading(true);
      await loadErp();
      setLoading(false);
    };
    getSupabase()
      .then(async (supabase) => {
        const { data } = await supabase.auth.getSession();
        await sync(data.session?.user.email ?? null, data.session?.user.id ?? null);
        unsubscribe = supabase.auth.onAuthStateChange((_event, session) => {
          // Supabase calls inside this callback can deadlock, so the work runs on the next tick.
          setTimeout(() => void sync(session?.user.email ?? null, session?.user.id ?? null), 0);
        }).data.subscription.unsubscribe;
      })
      .catch((error: unknown) => {
        setLiveEmail(null);
        setLiveError(error instanceof Error ? error.message : "Supabase client could not be initialised.");
      })
      .finally(() => setLoading(false));
    return () => unsubscribe?.();
  }, [loadErp]);

  const signInDemo = useCallback((role: Role) => {
    setActor(PERSONAS[role]);
    setActorState(PERSONAS[role]);
    try {
      sessionStorage.setItem(STORAGE_KEY, role);
    } catch {
      /* The session only stays in memory for this tab. */
    }
  }, []);

  const signInLive = useCallback(async (email: string, password: string) => {
    const supabase = await getSupabase();
    const { error } = await supabase.auth.signInWithPassword({ email, password });
    if (error) throw error;
  }, []);

  const signOut = useCallback(async () => {
    if (LIVE) {
      await (await getSupabase()).auth.signOut();
      return;
    }
    setActorState(null);
    try {
      sessionStorage.removeItem(STORAGE_KEY);
    } catch {
      /* Nothing to do if there is no stored session. */
    }
  }, []);

  const verifyMfa = useCallback(async (code: string) => {
    const supabase = await getSupabase();
    const { data, error } = await supabase.auth.mfa.listFactors();
    if (error) throw error;
    const factor = data.totp.find((f) => f.status === "verified");
    if (!factor) throw new Error("No authenticator app is set up for this account.");
    const result = await supabase.auth.mfa.challengeAndVerify({ factorId: factor.id, code });
    if (result.error) throw new Error("The code is not valid. Check the time on your phone and try again.");
  }, []);

  const retry = useCallback(() => {
    setLoading(true);
    void loadErp().finally(() => setLoading(false));
  }, [loadErp]);

  const value = useMemo<AuthValue>(
    () => ({
      actor,
      liveEmail,
      liveError,
      loading,
      signInDemo,
      signInLive,
      signOut,
      retry,
      mfaRequired,
      verifyMfa,
      can: (permission) => (!actor ? false : LIVE ? livePermissions.has(permission) : roleCan(actor.role, permission)),
    }),
    [actor, liveEmail, liveError, loading, livePermissions, signInDemo, signInLive, signOut, retry, mfaRequired, verifyMfa],
  );

  return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>;
}

export function useAuth() {
  const context = useContext(AuthContext);
  if (!context) throw new Error("useAuth must be used inside AuthProvider.");
  return context;
}

/** Returns the signed-in user on protected screens. */
export function useActor() {
  const { actor, can } = useAuth();
  if (!actor) throw new Error("No session found.");
  return { actor, can };
}
