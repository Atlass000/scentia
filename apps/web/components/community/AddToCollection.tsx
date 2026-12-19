'use client';

import Link from 'next/link';
import { useEffect, useState, type FormEvent } from 'react';
import { callApi, problemText } from '@/client/api';
import { Alert } from '@/components/ui/Alert';
import { Button } from '@/components/ui/Button';
import { useI18n } from '@/i18n/client';

type Item = { id: string; name: string };

// "Add to a collection" on the fragrance page. Shows nothing to signed-out visitors (the favorite button already links to sign-in).
export function AddToCollection({ fragranceId }: { fragranceId: string }) {
  const { t } = useI18n();
  const [items, setItems] = useState<Item[] | null>(null);
  const [choice, setChoice] = useState('');
  const [message, setMessage] = useState<{ kind: 'error' | 'success'; text: string } | null>(null);

  useEffect(() => {
    callApi('GET', '/api/v1/me/collections').then((r) => {
      if (!r.ok) return;
      const list = (r.data as { items: (Item & { hidden: boolean })[] }).items.filter((c) => !c.hidden);
      setItems(list);
      setChoice(list[0]?.id ?? '');
    });
  }, []);

  async function add(e: FormEvent) {
    e.preventDefault();
    const r = await callApi('PUT', `/api/v1/me/collections/${choice}/items/${encodeURIComponent(fragranceId)}`);
    setMessage(r.ok ? { kind: 'success', text: t('collections.added') } : { kind: 'error', text: problemText(r, t) });
  }

  if (items === null) return null;
  if (items.length === 0) return <Link href="/account#collections" className="underline underline-offset-4">{t('collections.createFirst')}</Link>;
  return (
    <form onSubmit={add} className="space-y-2">
      <label className="flex flex-col gap-1 text-sm">
        <span className="label-caps text-muted">{t('collections.addTo')}</span>
        <select value={choice} onChange={(e) => setChoice(e.target.value)} className="min-h-11 rounded-control border border-line-strong bg-surface px-3 text-ink">
          {items.map((c) => <option key={c.id} value={c.id}>{c.name}</option>)}
        </select>
      </label>
      <Button type="submit" variant="secondary">{t('collections.add')}</Button>
      {message && <Alert kind={message.kind}>{message.text}</Alert>}
    </form>
  );
}
