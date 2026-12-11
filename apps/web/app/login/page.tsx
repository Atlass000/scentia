'use client';

import Link from 'next/link';
import { useRouter } from 'next/navigation';
import { AuthForm } from '@/components/AuthForm';
import { useT } from '@/i18n/client';

export default function LoginPage() {
  const t = useT();
  const router = useRouter();
  return (
    <AuthForm
      title={t('login.title')}
      path="/api/v1/auth/login"
      submitLabel={t('login.submit')}
      fields={[
        { name: 'email', label: t('login.email'), type: 'email', autoComplete: 'email' },
        { name: 'password', label: t('login.password'), type: 'password', autoComplete: 'current-password' },
      ]}
      onSuccess={(result) => {
        // Password accepted, but the account still needs its second step (or its mandatory set-up).
        const next = (result.data as { twoFactor?: string } | null)?.twoFactor;
        if (next === 'verify') router.push('/two-factor');
        else if (next === 'setup') router.push('/two-factor/setup');
        else router.push('/account');
        return t('login.done');
      }}
      footer={
        <>
          <Link href="/forgot-password" className="underline">{t('login.forgot')}</Link> · <Link href="/register" className="underline">{t('login.create')}</Link>
        </>
      }
    />
  );
}
