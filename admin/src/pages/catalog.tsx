// admin/src/pages/catalog.tsx — the real fragrance catalog (phase 2)
// Records are created by the searchFragrances function (from sources) or by
// approving a submission. Admins can hide/unhide a record; nothing is deleted.
'use client';
import { useEffect, useState } from 'react';
import { collection, getDocs, doc, updateDoc, orderBy, query, limit } from 'firebase/firestore';
import { db } from '../lib/firebase';

interface SourceRef { source: string; sourceId: string; url?: string }
interface CatalogRow {
  id: string;
  name: string;
  house: string;
  year?: number;
  noteIds?: string[];
  unmappedNotes?: string[];
  sources?: SourceRef[];
  status: 'published' | 'hidden';
  saveCount?: number;
}

export default function CatalogPage() {
  const [items, setItems] = useState<CatalogRow[]>([]);
  const [filter, setFilter] = useState('');
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    getDocs(query(collection(db, 'catalog'), orderBy('updatedAt', 'desc'), limit(500)))
      .then(snap => setItems(snap.docs.map(d => ({ id: d.id, ...d.data() } as CatalogRow))))
      .catch(() => setError('Could not load the catalog.'));
  }, []);

  async function toggleHidden(row: CatalogRow) {
    const status = row.status === 'hidden' ? 'published' : 'hidden';
    await updateDoc(doc(db, 'catalog', row.id), { status });
    setItems(prev => prev.map(i => (i.id === row.id ? { ...i, status } : i)));
  }

  const q = filter.trim().toLowerCase();
  const shown = q ? items.filter(i => `${i.name} ${i.house}`.toLowerCase().includes(q)) : items;
  const unmapped = items.reduce((n, i) => n + (i.unmappedNotes?.length ?? 0), 0);

  return (
    <div style={css.page}>
      <div style={css.topBar}>
        <h1 style={css.title}>Catalog <span style={css.count}>{items.length}</span></h1>
        <input style={{ ...css.input, width: 260 }} placeholder="Filter by name or house" value={filter} onChange={e => setFilter(e.target.value)} />
      </div>
      <p style={css.hint}>
        Records come from Scento / Perfume Picks (on demand) and approved submissions. {unmapped} source note names
        are not in the vocabulary yet — see docs/GLOSSARY.md.
      </p>
      {error && <p style={{ color: '#c0392b' }}>{error}</p>}

      <div style={css.tableWrap}>
        <table style={css.table}>
          <thead>
            <tr>{['Name', 'House', 'Year', 'Notes', 'Sources', 'Saves', 'Status', ''].map(h => <th key={h} style={css.th}>{h}</th>)}</tr>
          </thead>
          <tbody>
            {shown.map(item => (
              <tr key={item.id} style={{ ...css.tr, opacity: item.status === 'hidden' ? 0.5 : 1 }}>
                <td style={css.td}><strong>{item.name}</strong></td>
                <td style={css.td}>{item.house}</td>
                <td style={css.td}>{item.year ?? '—'}</td>
                <td style={css.td}>{item.noteIds?.length ?? 0}</td>
                <td style={css.td}>
                  {(item.sources ?? []).map(s => (
                    s.url
                      ? <a key={s.source + s.sourceId} href={s.url} target="_blank" rel="noreferrer" style={{ marginRight: 8 }}>{s.source}</a>
                      : <span key={s.source + s.sourceId} style={{ marginRight: 8 }}>{s.source}</span>
                  ))}
                </td>
                <td style={css.td}>{item.saveCount ?? 0}</td>
                <td style={css.td}><span style={{ ...css.badge, ...(item.status === 'hidden' ? css.designer : css.niche) }}>{item.status}</span></td>
                <td style={css.td}>
                  <button type="button" style={css.deleteBtn} onClick={() => toggleHidden(item)}>
                    {item.status === 'hidden' ? 'Unhide' : 'Hide'}
                  </button>
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </div>
  );
}

const css: Record<string, React.CSSProperties> = {
  page: { padding: 40, fontFamily: '-apple-system,sans-serif' },
  topBar: { display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: 28 },
  title: { fontFamily: 'Georgia', fontSize: 24, fontWeight: 400, color: '#0a0a0a', margin: 0, display: 'flex', alignItems: 'center', gap: 12 },
  count: { fontFamily: 'Georgia', fontSize: 16, color: '#6b6b6b' },
  hint: { fontSize: 12, color: '#6b6b6b', margin: '0 0 20px 0', lineHeight: 1.6 },
  addBtn: { background: '#0a0a0a', color: 'white', border: 'none', padding: '10px 20px', fontSize: 11, letterSpacing: 2, textTransform: 'uppercase', cursor: 'pointer' },
  formBox: { background: 'white', border: '1px solid rgba(0,0,0,0.09)', padding: 28, marginBottom: 24 },
  formTitle: { fontFamily: 'Georgia', fontSize: 18, fontWeight: 400, margin: '0 0 20px 0' },
  formGrid: { display: 'grid', gridTemplateColumns: '1fr 1fr', gap: 16, marginBottom: 20 },
  field: { display: 'flex', flexDirection: 'column', gap: 6 },
  fieldLabel: { fontSize: 10, letterSpacing: 3, textTransform: 'uppercase', color: '#6b6b6b' },
  input: { border: '1px solid rgba(0,0,0,0.09)', padding: '10px 12px', fontSize: 13, outline: 'none', fontFamily: 'inherit' },
  saveBtn: { background: '#0a0a0a', color: 'white', border: 'none', padding: '12px 28px', fontSize: 11, letterSpacing: 2, textTransform: 'uppercase', cursor: 'pointer' },
  tableWrap: { overflowX: 'auto', border: '1px solid rgba(0,0,0,0.09)', background: 'white' },
  table: { width: '100%', borderCollapse: 'collapse', fontSize: 12 },
  th: { textAlign: 'left', padding: '10px 16px', fontSize: 9, letterSpacing: 3, textTransform: 'uppercase', color: '#6b6b6b', borderBottom: '1px solid rgba(0,0,0,0.09)', background: '#faf9f7' },
  tr: { borderBottom: '1px solid rgba(0,0,0,0.06)' },
  td: { padding: '13px 16px', color: '#1a1a1a' },
  badge: { fontSize: 9, letterSpacing: 2, padding: '3px 7px', textTransform: 'uppercase' },
  niche: { background: '#0a0a0a', color: 'white' },
  designer: { border: '1px solid rgba(0,0,0,0.12)', color: '#6b6b6b' },
  deleteBtn: { border: '1px solid rgba(200,0,0,0.2)', color: '#c0392b', background: 'none', padding: '5px 10px', fontSize: 10, cursor: 'pointer', letterSpacing: 1 },
};
