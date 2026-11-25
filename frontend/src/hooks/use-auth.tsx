import { createContext, useCallback, useContext, useEffect, useMemo, useState, type ReactNode } from "react";
import { can as roleCan, type Permission } from "@/data/permissions";
import { PERSONAS } from "@/data/seed";
import { setActor } from "@/data/store";
import type { Actor, Role } from "@/data/types";
import { getSupabase } from "@/lib/supabase";

export const DATA_MODE = import.meta.env.VITE_DATA_MODE === "live" ? "live" : "demo";
const STORAGE_KEY = "atlas-demo-role";

interface AuthValue {
  /** Demo oturumu. Live modda rol kaynağı ERP API olacağı için boş kalır. */
  actor: Actor | null;
  liveEmail: string | null;
  loading: boolean;
  signInDemo: (role: Role) => void;
  signInLive: (email: string, password: string) => Promise<void>;
  signOut: () => Promise<void>;
  can: (permission: Permission) => boolean;
}

const AuthContext = createContext<AuthValue | undefined>(undefined);

function restoreActor(): Actor | null {
  if (DATA_MODE !== "demo") return null;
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
  const [liveEmail, setLiveEmail] = useState<string | null>(null);
  const [loading, setLoading] = useState(DATA_MODE === "live");

  useEffect(() => {
    if (DATA_MODE !== "live") return;
    let active = true;
    let unsubscribe: (() => void) | undefined;
    getSupabase().then(({ auth }) => {
      if (!active) return;
      const { data } = auth.onAuthStateChange((_event, session) => {
        if (active) {
          setLiveEmail(session?.user.email ?? null);
          setLoading(false);
        }
      });
      unsubscribe = () => data.subscription.unsubscribe();
    }).catch(() => {
      if (active) setLoading(false);
    });
    return () => {
      active = false;
      unsubscribe?.();
    };
  }, []);

  const signInDemo = useCallback((role: Role) => {
    setActor(PERSONAS[role]);
    setActorState(PERSONAS[role]);
    try {
      sessionStorage.setItem(STORAGE_KEY, role);
    } catch {
      /* Oturum yalnızca bu sekmede bellekte kalır. */
    }
  }, []);

  const signInLive = useCallback(async (email: string, password: string) => {
    const supabase = await getSupabase();
    const { error } = await supabase.auth.signInWithPassword({ email, password });
    if (error) throw error;
  }, []);

  const signOut = useCallback(async () => {
    if (DATA_MODE === "live") {
      await (await getSupabase()).auth.signOut();
      return;
    }
    setActorState(null);
    try {
      sessionStorage.removeItem(STORAGE_KEY);
    } catch {
      /* Saklanan oturum yoksa yapılacak iş yok. */
    }
  }, []);

  const value = useMemo<AuthValue>(
    () => ({
      actor,
      liveEmail,
      loading,
      signInDemo,
      signInLive,
      signOut,
      can: (permission) => (actor ? roleCan(actor.role, permission) : false),
    }),
    [actor, liveEmail, loading, signInDemo, signInLive, signOut],
  );

  return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>;
}

export function useAuth() {
  const context = useContext(AuthContext);
  if (!context) throw new Error("useAuth, AuthProvider içinde kullanılmalı.");
  return context;
}

/** Korumalı ekranlarda oturumdaki kullanıcıyı döndürür. */
export function useActor() {
  const { actor, can } = useAuth();
  if (!actor) throw new Error("Oturum bulunamadı.");
  return { actor, can };
}
