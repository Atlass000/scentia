'use client';

import Link from 'next/link';
import { useSearchParams } from 'next/navigation';
import { Suspense } from 'react';
import { AuthForm } from '@/components/AuthForm';
import { useT } from '@/i18n/client';

function Confirm() {
  const t = useT();
  const params = useSearchParams();
  return (
    <AuthForm
      title={t('confirm.title')}
      intro={t('confirm.intro')}
      path="/api/v1/auth/confirm-email"
      submitLabel={t('confirm.submit')}
      extra={{ userId: params.get('userId'), token: params.get('token') }}
      fields={[{ name: 'password', label: t('confirm.password'), type: 'password', autoComplete: 'new-password', hint: t('confirm.hint') }]}
      onSuccess={() => (
        <>
          {t('confirm.done')} <Link href="/login" className="underline">{t('login.submit')}</Link>
        </>
      )}
    />
  );
}

export default function ConfirmEmailPage() {
  return (
    <Suspense>
      <Confirm />
    </Suspense>
  );
}
