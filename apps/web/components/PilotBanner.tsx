'use client';

import { useEffect, useState } from 'react';
import { callApi } from '@/client/api';
import { useT } from '@/i18n/client';

/** A short note in the footer while the closed pilot runs. It disappears when the pilot setting is switched off. */
export function PilotBanner() {
  const t = useT();
  const [pilot, setPilot] = useState(false);
  const [feedback, setFeedback] = useState<string | null>(null);
  useEffect(() => {
    let alive = true;
    void callApi('GET', '/api/v1/auth/pilot').then((r) => {
      const data = r.ok ? (r.data as { inviteRequired?: boolean; feedbackEmail?: string | null } | null) : null;
      if (alive && data?.inviteRequired) {
        setPilot(true);
        if (typeof data.feedbackEmail === 'string') setFeedback(data.feedbackEmail);
      }
    });
    return () => {
      alive = false;
    };
  }, []);
  if (!pilot) return null;
  return (
    <p className="w-full text-xs text-muted" data-testid="pilot-note">
      {t('pilot.note')}
      {feedback && (
        <>
          {' '}
          <a href={`mailto:${feedback}?subject=${encodeURIComponent(t('pilot.feedbackSubject'))}`} className="inline-flex min-h-11 items-center underline underline-offset-4" data-testid="pilot-feedback">{t('pilot.feedback')}</a>
        </>
      )}
    </p>
  );
}
