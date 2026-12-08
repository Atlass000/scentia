// admin/src/pages/submissions.tsx — review users' "missing fragrance" suggestions.
// Approving runs the reviewSubmission function, which normalizes the record and
// merges it into the catalog with "Suggested by the Scentia community" attribution.
'use client';
import { useEffect, useState } from 'react';
import { collection, getDocs, orderBy, query, where, limit } from 'firebase/firestore';
import { httpsCallable } from 'firebase/functions';
import { db, functions } from '../lib/firebase';

interface Submission {
  id: string;
  uid: string;
  name: string;
  house: string;
  year?: number;
  notes?: { top?: string[]; heart?: string[]; base?: string[] };
  url?: string;
  comment?: string;
}

const review = httpsCallable<{ submissionId: string; decision: 'approve' | 'reject'; note?: string }, { status: string; catalogId: string | null }>(
  functions, 'reviewSubmission');

export default function SubmissionsPage() {
  const [items, setItems] = useState<Submission[]>([]);
  const [busy, setBusy] = useState<string | null>(null);
  const [message, setMessage] = useState<string | null>(null);

  useEffect(() => {
    getDocs(query(collection(db, 'catalogSubmissions'), where('status', '==', 'pending'), orderBy('createdAt', 'desc'), limit(200)))
      .then(snap => setItems(snap.docs.map(d => ({ id: d.id, ...d.data() } as Submission))))
      .catch(() => setMessage('Could not load submissions.'));
  }, []);

  async function decide(s: Submission, decision: 'approve' | 'reject') {
    setBusy(s.id);
    setMessage(null);
    try {
      const { data } = await review({ submissionId: s.id, decision });
      setItems(prev => prev.filter(i => i.id !== s.id));
      setMessage(decision === 'approve' ? `Approved → catalog/${data.catalogId}` : `Rejected "${s.name}"`);
    } catch (e) {
      setMessage(`Failed: ${(e as Error).message}`);
    } finally {
      setBusy(null);
    }
  }

  return (
    <div style={css.page}>
      <h1 style={css.title}>Submissions <span style={css.count}>{items.length} pending</span></h1>
      <p style={css.hint}>Check the fragrance exists (official page) before approving. Approved data is shown to users with community attribution.</p>
      {message && <p style={css.message}>{message}</p>}
      {items.map(s => (
        <div key={s.id} style={css.card}>
          <div style={{ flex: 1 }}>
            <div style={css.name}>{s.name} <span style={css.house}>— {s.house}{s.year ? ` (${s.year})` : ''}</span></div>
            {s.notes && <div style={css.meta}>Notes: {[...(s.notes.top ?? []), ...(s.notes.heart ?? []), ...(s.notes.base ?? [])].join(', ') || '—'}</div>}
            {s.url && <div style={css.meta}><a href={s.url} target="_blank" rel="noreferrer">{s.url}</a></div>}
            {s.comment && <div style={css.meta}>“{s.comment}”</div>}
          </div>
          <div style={{ display: 'flex', gap: 8 }}>
            <button type="button" style={css.approve} disabled={busy === s.id} onClick={() => decide(s, 'approve')}>Approve</button>
            <button type="button" style={css.reject} disabled={busy === s.id} onClick={() => decide(s, 'reject')}>Reject</button>
          </div>
        </div>
      ))}
      {!items.length && !message && <p style={css.hint}>Nothing to review.</p>}
    </div>
  );
}

const css: Record<string, React.CSSProperties> = {
  page: { padding: 40, fontFamily: '-apple-system,sans-serif', maxWidth: 960 },
  title: { fontFamily: 'Georgia', fontSize: 24, fontWeight: 400, color: '#0a0a0a', margin: '0 0 8px 0' },
  count: { fontFamily: 'Georgia', fontSize: 16, color: '#6b6b6b' },
  hint: { fontSize: 12, color: '#6b6b6b', margin: '0 0 20px 0', lineHeight: 1.6 },
  message: { fontSize: 13, color: '#1a1a1a', background: '#faf9f7', border: '1px solid rgba(0,0,0,0.09)', padding: '10px 14px' },
  card: { display: 'flex', gap: 16, alignItems: 'flex-start', background: 'white', border: '1px solid rgba(0,0,0,0.09)', padding: 20, marginBottom: 12 },
  name: { fontFamily: 'Georgia', fontSize: 17, color: '#0a0a0a', marginBottom: 6 },
  house: { fontFamily: '-apple-system,sans-serif', fontSize: 13, color: '#6b6b6b' },
  meta: { fontSize: 12, color: '#555', marginTop: 4, lineHeight: 1.5 },
  approve: { background: '#0a0a0a', color: 'white', border: 'none', padding: '8px 16px', fontSize: 11, letterSpacing: 1, cursor: 'pointer' },
  reject: { background: 'none', color: '#c0392b', border: '1px solid rgba(200,0,0,0.2)', padding: '8px 16px', fontSize: 11, letterSpacing: 1, cursor: 'pointer' },
};
