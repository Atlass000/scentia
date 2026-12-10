'use client';

import Link from 'next/link';
import { useSearchParams } from 'next/navigation';
import { Suspense } from 'react';
import { AuthForm } from '@/components/AuthForm';
import { useT } from '@/i18n/client';

function ResetForm() {
  const t = useT();
  const params = useSearchParams();
  return (
    <AuthForm
      title={t('reset.title')}
      path="/api/v1/auth/reset-password"
      submitLabel={t('reset.submit')}
      extra={{ userId: params.get('userId'), token: params.get('token') }}
      fields={[{ name: 'newPassword', label: t('reset.password'), type: 'password', autoComplete: 'new-password', hint: t('reset.hint') }]}
      onSuccess={() => (
        <>
          {t('reset.done')} <Link href="/login" className="underline">{t('login.submit')}</Link>
        </>
      )}
    />
  );
}

export default function ResetPasswordPage() {
  return (
    <Suspense>
      <ResetForm />
    </Suspense>
  );
}
