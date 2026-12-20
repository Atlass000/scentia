'use client';

import Link from 'next/link';
import { useRouter } from 'next/navigation';
import { useEffect, useState, type ReactNode } from 'react';
import { callApi } from '@/client/api';
import { Alert } from '@/components/ui/Alert';
import { Container } from '@/components/ui/Container';
import { useT } from '@/i18n/client';

// Asks the API whether this session is an admin. The API is the only judge: this only decides what to show.
export function AdminShell({ children }: { children: ReactNode }) {
  const t = useT();
  const router = useRouter();
  const [state, setState] = useState<'loading' | 'ok' | 'denied'>('loading');

  useEffect(() => {
    callApi('GET', '/api/v1/admin/whoami').then((r) => {
      if (r.status === 401) router.replace('/login');
      else setState(r.ok ? 'ok' : 'denied');
    });
  }, [router]);

  if (state === 'loading') return <Container><p role="status">{t('account.loading')}</p></Container>;
  if (state === 'denied') return <Container narrow><Alert kind="error">{t('admin.denied')}</Alert></Container>;

  return (
    <div className="mx-auto w-full max-w-5xl px-6 py-8">
      <p className="text-sm font-semibold uppercase tracking-wide text-danger">{t('admin.badge')}</p>
      <nav aria-label={t('admin.nav')} className="mt-2 flex flex-wrap gap-x-5 gap-y-1 border-b border-line pb-3 text-sm">
        <Link href="/admin" className="py-2 underline-offset-4 hover:underline">{t('admin.nav.dashboard')}</Link>
        <Link href="/admin/catalog" className="py-2 underline-offset-4 hover:underline">{t('admin.nav.catalog')}</Link>
        <Link href="/admin/review" className="py-2 underline-offset-4 hover:underline">{t('admin.nav.review')}</Link>
        <Link href="/admin/moderation" className="py-2 underline-offset-4 hover:underline">{t('admin.nav.moderation')}</Link>
        <Link href="/admin/sellers" className="py-2 underline-offset-4 hover:underline">{t('admin.nav.sellers')}</Link>
        <Link href="/admin/catalog-staging" className="py-2 underline-offset-4 hover:underline">{t('admin.nav.staging')}</Link>
        <Link href="/admin/invitations" className="py-2 underline-offset-4 hover:underline">{t('admin.nav.invitations')}</Link>
        <Link href="/admin/users" className="py-2 underline-offset-4 hover:underline">{t('admin.nav.users')}</Link>
        <Link href="/admin/audit" className="py-2 underline-offset-4 hover:underline">{t('admin.nav.audit')}</Link>
      </nav>
      <div className="mt-6">{children}</div>
    </div>
  );
}
