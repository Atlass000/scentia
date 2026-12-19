'use client';

import { useEffect, useState } from 'react';
import { callApi } from '@/client/api';
import { useT } from '@/i18n/client';

/** A short note in the footer while the closed pilot runs. It disappears when the pilot setting is switched off. */
export function PilotBanner() {
  const t = useT();
  const [pilot, setPilot] = useState(false);
  useEffect(() => {
    let alive = true;
    void callApi('GET', '/api/v1/auth/pilot').then((r) => {
      if (alive && r.ok && (r.data as { inviteRequired?: boolean } | null)?.inviteRequired) setPilot(true);
    });
    return () => {
      alive = false;
    };
  }, []);
  if (!pilot) return null;
  return <p className="w-full text-xs text-muted" data-testid="pilot-note">{t('pilot.note')}</p>;
}
