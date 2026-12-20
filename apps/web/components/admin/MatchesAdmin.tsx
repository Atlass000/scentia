'use client';

import { useCallback, useEffect, useState } from 'react';
import { callApi, problemText } from '@/client/api';
import { Alert } from '@/components/ui/Alert';
import { Button } from '@/components/ui/Button';
import { TextField } from '@/components/ui/TextField';
import { useI18n } from '@/i18n/client';
import type { MessageKey } from '@/i18n/translate';

export type MatchOption = { variantId: string; label: string; confidence: number; reasons: string[] };
export type MatchRow = { id: string; sellerId: string; feedBrand: string; feedName: string; sizeMl: number | null; url: string; price: number | null; status: string; candidates: MatchOption[] };
type Rule = { id: string; sellerId: string; feedBrand: string; feedName: string; sizeMl: number | null; variantId: string; label: string };

const reasonKeys: Record<string, MessageKey> = {
  same_brand: 'admin.matches.reason.same_brand',
  same_name: 'admin.matches.reason.same_name',
  name_close: 'admin.matches.reason.name_close',
  concentration_differs: 'admin.matches.reason.concentration_differs',
};

// Shop rows whose name is close to one of our fragrances but not exact: a person decides, nothing is linked by guess.
export function MatchesAdmin({ onCount }: { onCount?: (count: number) => void }) {
  const { t } = useI18n();
  const [rows, setRows] = useState<MatchRow[]>([]);
  const [rules, setRules] = useState<Rule[]>([]);
  const [choice, setChoice] = useState<Record<string, string>>({});
  const [password, setPassword] = useState('');
  const [msg, setMsg] = useState<{ kind: 'error' | 'success'; text: string } | null>(null);

  const load = useCallback(async () => {
    const m = await callApi('GET', '/api/v1/admin/matches?status=pending');
    if (m.ok) {
      const list = m.data as MatchRow[];
      setRows(list);
      onCount?.(list.length);
    } else setMsg({ kind: 'error', text: t('account.loadError') });
    const r = await callApi('GET', '/api/v1/admin/feed-matches');
    if (r.ok) setRules(r.data as Rule[]);
  }, [t, onCount]);

  useEffect(() => {
    // Initial load of the queue.
    // eslint-disable-next-line react-hooks/set-state-in-effect
    void load();
  }, [load]);

  async function decide(e: React.FormEvent, row: MatchRow) {
    e.preventDefault();
    const picked = choice[row.id];
    if (!picked) return setMsg({ kind: 'error', text: t('admin.matches.chooseFirst') });
    const r = picked === 'none'
      ? await callApi('POST', `/api/v1/admin/matches/${row.id}/reject`, { password })
      : await callApi('POST', `/api/v1/admin/matches/${row.id}/confirm`, { variantId: picked, password });
    if (!r.ok) return setMsg({ kind: 'error', text: problemText(r, t) });
    setMsg({ kind: 'success', text: t(picked === 'none' ? 'admin.matches.rejected' : 'admin.matches.confirmed') });
    setPassword('');
    void load();
  }

  async function revoke(rule: Rule) {
    const r = await callApi('DELETE', `/api/v1/admin/feed-matches/${rule.id}`, { password });
    if (!r.ok) return setMsg({ kind: 'error', text: problemText(r, t) });
    setMsg({ kind: 'success', text: t('admin.matches.revoked') });
    setPassword('');
    void load();
  }

  return (
    <div>
      <h2 className="display-section">{t('admin.matches.title')}</h2>
      <p className="mt-2 max-w-prose text-sm text-muted">{t('admin.matches.intro')}</p>
      {msg && <div className="mt-4"><Alert kind={msg.kind}>{msg.text}</Alert></div>}
      <div className="mt-4 max-w-sm">
        <TextField label={t('admin.moderation.password')} type="password" autoComplete="current-password" value={password} onChange={(e) => setPassword(e.target.value)} />
      </div>

      <ul className="mt-6 space-y-6" data-testid="matches-list">
        {rows.map((row) => (
          <li key={row.id} className="border-t border-line pt-4">
            <form onSubmit={(e) => void decide(e, row)}>
              <fieldset>
                <legend className="font-medium">{t('admin.matches.row', { brand: row.feedBrand, name: row.feedName })}</legend>
                <p className="mt-1 text-sm text-muted">{t('admin.matches.rowDetail', { shop: row.sellerId, size: row.sizeMl ?? '-', price: row.price ?? '-' })}</p>
                <p className="mt-3 text-sm">{t('admin.matches.candidates')}</p>
                <div className="mt-2 space-y-1">
                  {row.candidates.map((c) => (
                    <label key={c.variantId} className="flex min-h-11 items-center gap-3 text-sm">
                      <input type="radio" name={`m-${row.id}`} value={c.variantId} checked={choice[row.id] === c.variantId} onChange={() => setChoice({ ...choice, [row.id]: c.variantId })} />
                      <span>
                        {c.label}
                        <span className="block text-xs text-muted">
                          {t('admin.matches.confidence', { value: c.confidence.toFixed(2) })} · {c.reasons.map((x) => (reasonKeys[x] ? t(reasonKeys[x]) : x)).join(', ')}
                        </span>
                      </span>
                    </label>
                  ))}
                  <label className="flex min-h-11 items-center gap-3 text-sm">
                    <input type="radio" name={`m-${row.id}`} value="none" checked={choice[row.id] === 'none'} onChange={() => setChoice({ ...choice, [row.id]: 'none' })} />
                    {t('admin.matches.none')}
                  </label>
                </div>
              </fieldset>
              <div className="mt-2">
                <Button type="submit" variant="secondary">{t(choice[row.id] === 'none' ? 'admin.matches.reject' : 'admin.matches.confirm')}</Button>
              </div>
            </form>
          </li>
        ))}
        {rows.length === 0 && <li className="text-sm text-muted">{t('admin.matches.empty')}</li>}
      </ul>

      <h3 className="display-section mt-10">{t('admin.matches.rules')}</h3>
      <ul className="mt-3 space-y-2" data-testid="rules-list">
        {rules.map((r) => (
          <li key={r.id} className="flex flex-wrap items-center gap-3 border-t border-line py-2 text-sm">
            <span>{t('admin.matches.rule', { brand: r.feedBrand, name: r.feedName, size: r.sizeMl ?? '-', variant: r.label })}</span>
            <Button type="button" variant="secondary" onClick={() => void revoke(r)}>{t('admin.matches.revoke')}</Button>
          </li>
        ))}
        {rules.length === 0 && <li className="text-sm text-muted">{t('admin.matches.rulesEmpty')}</li>}
      </ul>
    </div>
  );
}
