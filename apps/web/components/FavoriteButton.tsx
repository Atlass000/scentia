'use client';

import Link from 'next/link';
import { useEffect, useState } from 'react';
import { callApi } from '@/client/api';
import { Alert } from '@/components/ui/Alert';
import { Button } from '@/components/ui/Button';
import { useT } from '@/i18n/client';

type State = 'loading' | 'anonymous' | 'saved' | 'unsaved';

// Save / remove a favorite. Visitors without a session see a sign-in link instead.
export function FavoriteButton({ fragranceId }: { fragranceId: string }) {
  const t = useT();
  const [state, setState] = useState<State>('loading');
  const [message, setMessage] = useState<string | null>(null);

  useEffect(() => {
    let alive = true;
    callApi('GET', '/api/v1/me/favorites').then((r) => {
      if (!alive) return;
      if (r.status === 401) return setState('anonymous');
      const items = (r.data as { items?: { fragranceId: string }[] } | null)?.items ?? [];
      setState(items.some((i) => i.fragranceId === fragranceId) ? 'saved' : 'unsaved');
    });
    return () => {
      alive = false;
    };
  }, [fragranceId]);

  async function toggle() {
    setMessage(null);
    const path = `/api/v1/me/favorites/${encodeURIComponent(fragranceId)}`;
    const saving = state === 'unsaved';
    const result = await callApi(saving ? 'PUT' : 'DELETE', path);
    if (result.status === 409) return setMessage(t('fav.limit'));
    if (!result.ok) return setMessage(t('fav.error'));
    setState(saving ? 'saved' : 'unsaved');
  }

  if (state === 'loading') return null;
  if (state === 'anonymous') {
    return <Link href="/login" className="underline underline-offset-4">{t('fav.signIn')}</Link>;
  }
  return (
    <div className="space-y-2">
      <Button type="button" variant={state === 'saved' ? 'primary' : 'secondary'} aria-pressed={state === 'saved'} onClick={toggle}>
        {state === 'saved' ? t('fav.saved') : t('fav.save')}
      </Button>
      {message && <Alert kind="error">{message}</Alert>}
    </div>
  );
}
