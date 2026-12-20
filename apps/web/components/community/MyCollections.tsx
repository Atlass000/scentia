'use client';

import Link from 'next/link';
import { useCallback, useEffect, useState, type FormEvent } from 'react';
import { callApi, problemText } from '@/client/api';
import { Alert } from '@/components/ui/Alert';
import { Button } from '@/components/ui/Button';
import { Container } from '@/components/ui/Container';
import { TextField } from '@/components/ui/TextField';
import { useI18n } from '@/i18n/client';

type Row = { id: string; name: string; description: string; isPublic: boolean; held: boolean; hidden: boolean; reason: string | null; items: number };
type Detail = { items: { id: string; name: string; house: string }[] };

// "My collections" and the nickname on the account page.
export function MyCollections() {
  const { t, locale } = useI18n();
  const [rows, setRows] = useState<Row[] | null>(null);
  const [nickname, setNickname] = useState<string | null>(null);
  const [nick, setNick] = useState('');
  const [name, setName] = useState('');
  const [description, setDescription] = useState('');
  const [isPublic, setIsPublic] = useState(false);
  const [open, setOpen] = useState<string | null>(null);
  const [detail, setDetail] = useState<Detail | null>(null);
  const [confirming, setConfirming] = useState<string | null>(null);
  const [message, setMessage] = useState<{ kind: 'error' | 'success'; text: string } | null>(null);

  const load = useCallback(async () => {
    const [c, n] = await Promise.all([callApi('GET', '/api/v1/me/collections'), callApi('GET', '/api/v1/me/nickname')]);
    if (c.ok) setRows((c.data as { items: Row[] }).items);
    if (n.ok) setNickname((n.data as { nickname: string | null }).nickname);
  }, []);

  useEffect(() => {
    // Initial load of the user's own collections and nickname.
    // eslint-disable-next-line react-hooks/set-state-in-effect
    void load();
  }, [load]);

  async function saveNickname(e: FormEvent) {
    e.preventDefault();
    const r = await callApi('PUT', '/api/v1/me/nickname', { nickname: nick });
    if (!r.ok) return setMessage({ kind: 'error', text: problemText(r, t) });
    setMessage({ kind: 'success', text: t('community.nicknameSaved') });
    setNick('');
    void load();
  }

  async function create(e: FormEvent) {
    e.preventDefault();
    const r = await callApi('POST', '/api/v1/me/collections', { name, description, isPublic });
    if (!r.ok) return setMessage({ kind: 'error', text: problemText(r, t) });
    setMessage({ kind: 'success', text: t('collections.created') });
    setName('');
    setDescription('');
    setIsPublic(false);
    void load();
  }

  async function togglePublic(row: Row) {
    const r = await callApi('PUT', `/api/v1/me/collections/${row.id}`, { name: row.name, description: row.description, isPublic: !row.isPublic });
    if (!r.ok) return setMessage({ kind: 'error', text: problemText(r, t) });
    void load();
  }

  async function remove(id: string) {
    if (confirming !== id) return setConfirming(id);
    await callApi('DELETE', `/api/v1/me/collections/${id}`);
    setConfirming(null);
    setOpen(null);
    void load();
  }

  async function toggleOpen(id: string) {
    if (open === id) return setOpen(null);
    const r = await callApi('GET', `/api/v1/me/collections/${id}`);
    if (r.ok) {
      setDetail(r.data as Detail);
      setOpen(id);
    }
  }

  async function removeItem(id: string, fragranceId: string) {
    await callApi('DELETE', `/api/v1/me/collections/${id}/items/${encodeURIComponent(fragranceId)}`);
    const r = await callApi('GET', `/api/v1/me/collections/${id}`);
    if (r.ok) setDetail(r.data as Detail);
    void load();
  }

  if (rows === null) return null;
  return (
    <Container narrow>
      <section id="collections" aria-labelledby="collections-title" className="mt-10 border-t border-line pt-6">
        <h2 id="collections-title" className="display-section">{t('collections.title')}</h2>
        <p className="mt-1 text-sm text-muted">{nickname ? t('community.writingAs', { name: nickname }) : t('collections.noNickname')}</p>
        {message && <div className="mt-3"><Alert kind={message.kind}>{message.text}</Alert></div>}

        <form onSubmit={saveNickname} className="mt-4 flex max-w-sm flex-col gap-3">
          <TextField label={nickname ? t('community.nicknameChange') : t('community.nickname')} hint={t('community.nicknameHint')} value={nick} maxLength={24} onChange={(e) => setNick(e.target.value)} />
          <Button type="submit" variant="secondary" className="self-start">{t('community.nicknameSave')}</Button>
        </form>

        <ul className="mt-6 space-y-3">
          {rows.map((row) => (
            <li key={row.id} className="border-t border-line py-4">
              <p className="font-medium">
                {row.name}
                <span className="ml-3 text-sm text-muted">
                  {row.hidden ? t('collections.hidden') : row.held ? t('collections.held') : row.isPublic ? t('collections.public') : t('collections.private')} · {t('collections.count', { count: row.items })}
                </span>
              </p>
              {row.description && <p className="mt-1 text-sm text-muted">{row.description}</p>}
              {row.held && <p className="mt-1 text-sm" role="status">{t('collections.heldNote')}</p>}
              {!row.isPublic && !row.held && row.reason && <p className="mt-1 text-sm">{t('collections.notApproved')}</p>}
              <div className="mt-2 flex flex-wrap gap-3">
                <Button type="button" variant="secondary" aria-expanded={open === row.id} onClick={() => toggleOpen(row.id)}>{open === row.id ? t('collections.hide') : t('collections.show')}</Button>
                {!row.hidden && <Button type="button" variant="secondary" onClick={() => togglePublic(row)}>{row.isPublic ? t('collections.makePrivate') : t('collections.makePublic')}</Button>}
                {row.isPublic && !row.hidden && !row.held && <Link href={`/${locale}/collections/${row.id}`} prefetch={false} className="inline-flex min-h-11 items-center underline underline-offset-4">{t('collections.openPage')}</Link>}
                <Button type="button" variant="secondary" onClick={() => remove(row.id)}>{confirming === row.id ? t('collections.confirmDelete') : t('collections.delete')}</Button>
              </div>
              {open === row.id && detail && (
                <ul className="mt-3 space-y-1 text-sm">
                  {detail.items.length === 0 && <li className="text-muted">{t('collections.empty')}</li>}
                  {detail.items.map((i) => (
                    <li key={i.id} className="flex items-center gap-3">
                      <Link href={`/${locale}/fragrance/${i.id}`} className="underline underline-offset-4">{i.name}</Link>
                      <span className="text-muted">{i.house}</span>
                      <button type="button" onClick={() => removeItem(row.id, i.id)} className="inline-flex min-h-11 items-center text-muted underline underline-offset-4 hover:text-accent">{t('collections.removeItem')}</button>
                    </li>
                  ))}
                </ul>
              )}
            </li>
          ))}
        </ul>

        <form onSubmit={create} className="mt-6 max-w-md space-y-3">
          <h3 className="label-caps text-muted">{t('collections.new')}</h3>
          <TextField label={t('collections.name')} value={name} maxLength={60} onChange={(e) => setName(e.target.value)} required />
          <TextField label={t('collections.description')} value={description} maxLength={300} onChange={(e) => setDescription(e.target.value)} />
          <label className="flex min-h-11 items-center gap-3 text-sm">
            <input type="checkbox" checked={isPublic} onChange={(e) => setIsPublic(e.target.checked)} className="h-5 w-5" />
            {t('collections.shareLabel')}
          </label>
          <Button type="submit">{t('collections.create')}</Button>
        </form>
      </section>
    </Container>
  );
}
