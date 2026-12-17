'use client';

import { useRouter } from 'next/navigation';
import { useEffect } from 'react';
import { ForYou } from '@/components/ForYou';
import { Container } from '@/components/ui/Container';
import { callApi } from '@/client/api';
import { useT } from '@/i18n/client';

export default function ForYouPage() {
  const t = useT();
  const router = useRouter();

  useEffect(() => {
    // Signed-out visitors are sent to sign in (the API answers 401 for them).
    callApi('GET', '/api/v1/me').then((r) => {
      if (!r.ok) router.replace('/login');
    });
  }, [router]);

  return (
    <Container>
      <h1 className="text-3xl font-semibold tracking-tight">{t('foryou.title')}</h1>
      <p className="mt-2 max-w-prose text-muted">{t('foryou.intro')}</p>
      <ForYou />
    </Container>
  );
}
