// admin/src/components/AdminGate.tsx
// Every admin page is rendered inside this gate: the visitor must sign in with
// Google AND have a document at admins/{uid} with role "admin". The Firestore
// rules enforce the same check on every read/write; this gate keeps
// non-admins from seeing the panel at all.
import { ReactNode, useEffect, useState } from 'react';
import { GoogleAuthProvider, onAuthStateChanged, signInWithPopup, signOut, User } from 'firebase/auth';
import { doc, getDoc } from 'firebase/firestore';
import { auth, db } from '../lib/firebase';

type GateState =
  | { status: 'loading' }
  | { status: 'signed-out' }
  | { status: 'denied'; user: User }
  | { status: 'admin'; user: User };

async function isAdmin(uid: string): Promise<boolean> {
  try {
    const snap = await getDoc(doc(db, 'admins', uid));
    return snap.exists() && snap.data()?.role === 'admin';
  } catch {
    return false; // permission denied or offline: fail closed
  }
}

export default function AdminGate({ children }: { children: ReactNode }) {
  const [state, setState] = useState<GateState>({ status: 'loading' });
  const [error, setError] = useState<string | null>(null);

  useEffect(() => onAuthStateChanged(auth, async (user) => {
    if (!user) return setState({ status: 'signed-out' });
    setState((await isAdmin(user.uid)) ? { status: 'admin', user } : { status: 'denied', user });
  }), []);

  async function signIn() {
    setError(null);
    try {
      await signInWithPopup(auth, new GoogleAuthProvider());
    } catch {
      setError('Sign-in failed. Please try again.');
    }
  }

  if (state.status === 'admin') return <>{children}</>;

  return (
    <div style={css.wrap}>
      <div style={css.card}>
        <div style={css.logo}>Scentia</div>
        <div style={css.badge}>Admin</div>
        {state.status === 'loading' && <p style={css.text}>Checking access…</p>}
        {state.status === 'signed-out' && (
          <>
            <p style={css.text}>Sign in with an admin Google account to continue.</p>
            <button type="button" style={css.button} onClick={signIn}>Sign in with Google</button>
            {error && <p style={css.error}>{error}</p>}
          </>
        )}
        {state.status === 'denied' && (
          <>
            <p style={css.text}>{state.user.email} does not have admin access.</p>
            <button type="button" style={css.button} onClick={() => signOut(auth)}>Use another account</button>
          </>
        )}
      </div>
    </div>
  );
}

const css: Record<string, React.CSSProperties> = {
  wrap: { minHeight: '100vh', display: 'flex', alignItems: 'center', justifyContent: 'center', background: '#faf9f7', fontFamily: '-apple-system,BlinkMacSystemFont,sans-serif' },
  card: { background: 'white', border: '1px solid #e8e4df', padding: '40px 48px', textAlign: 'center', maxWidth: 380 },
  logo: { fontFamily: 'Georgia', fontSize: 28, fontStyle: 'italic', color: '#0a0a0a' },
  badge: { display: 'inline-block', fontSize: 9, letterSpacing: 2, color: '#8b7355', border: '1px solid #8b7355', padding: '2px 6px', textTransform: 'uppercase', margin: '8px 0 24px' },
  text: { fontSize: 14, color: '#555', lineHeight: 1.6, margin: '0 0 20px' },
  button: { background: '#0a0a0a', color: 'white', border: 'none', padding: '12px 24px', fontSize: 13, letterSpacing: 1, cursor: 'pointer' },
  error: { fontSize: 13, color: '#b3261e', marginTop: 16 },
};
