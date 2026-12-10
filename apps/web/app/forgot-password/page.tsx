'use client';

import { AuthForm } from '@/components/AuthForm';
import { useT } from '@/i18n/client';

export default function ForgotPasswordPage() {
  const t = useT();
  return (
    <AuthForm
      title={t('forgot.title')}
      intro={t('forgot.intro')}
      path="/api/v1/auth/forgot-password"
      submitLabel={t('forgot.submit')}
      fields={[{ name: 'email', label: t('forgot.email'), type: 'email', autoComplete: 'email' }]}
      onSuccess={() => t('forgot.done')}
    />
  );
}
