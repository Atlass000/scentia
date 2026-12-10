'use client';

import Link from 'next/link';
import { Suspense } from 'react';
import { RefCapture } from '@/components/RefCapture';
import { AuthForm } from '@/components/AuthForm';
import { useT } from '@/i18n/client';

export default function RegisterPage() {
  const t = useT();
  return (
    <>
      <Suspense fallback={null}><RefCapture /></Suspense>
    <AuthForm
      title={t('register.title')}
      intro={t('register.intro')}
      path="/api/v1/auth/register"
      submitLabel={t('register.submit')}
      fields={[
        { name: 'displayName', label: t('register.name'), autoComplete: 'name' },
        { name: 'email', label: t('register.email'), type: 'email', autoComplete: 'email' },
      ]}
      onSuccess={() => t('register.done')}
      footer={
        <>
          {t('register.haveAccount')} <Link href="/login" className="underline">{t('login.submit')}</Link>
        </>
      }
    />
    </>
  );
}
