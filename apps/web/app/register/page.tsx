'use client';

import Link from 'next/link';
import { Suspense } from 'react';
import { RefCapture } from '@/components/RefCapture';
import { AuthForm } from '@/components/AuthForm';
import { useInviteRequired } from '@/components/PilotContext';
import { useT } from '@/i18n/client';

export default function RegisterPage() {
  const t = useT();
  const invite = useInviteRequired();
  return (
    <>
      <Suspense fallback={null}><RefCapture /></Suspense>
    <AuthForm
      title={t('register.title')}
      intro={t('register.intro')}
      path="/api/v1/auth/register"
      humanCheck
      submitLabel={t('register.submit')}
      fields={[
        ...(invite ? [{ name: 'inviteCode', label: t('register.invite'), autoComplete: 'off', hint: t('register.inviteHint') }] : []),
        { name: 'displayName', label: t('register.name'), autoComplete: 'name' },
        { name: 'email', label: t('register.email'), type: 'email', autoComplete: 'email' },
        { name: 'dateOfBirth', label: t('register.dob'), type: 'date', autoComplete: 'bday', hint: t('register.dobHint') },
        { name: 'ageConfirmed', label: t('register.age'), type: 'checkbox' },
        {
          name: 'termsAccepted',
          type: 'checkbox',
          label: (
            <>
              {t('register.termsPrefix')} <Link href="/terms" className="inline-block py-3 underline">{t('footer.terms')}</Link>{' '}
              {t('register.termsAnd')} <Link href="/privacy" className="inline-block py-3 underline">{t('footer.privacy')}</Link>
            </>
          ),
        },
        { name: 'marketingOptIn', label: t('register.marketing'), type: 'checkbox', optional: true },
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
