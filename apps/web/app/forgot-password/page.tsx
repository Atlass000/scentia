'use client';

import { AuthForm } from '@/components/AuthForm';

export default function ForgotPasswordPage() {
  return (
    <AuthForm
      title="Reset your password"
      intro="Enter your e-mail address and we will send you a link if an account exists."
      path="/api/v1/auth/forgot-password"
      submitLabel="Send link"
      fields={[{ name: 'email', label: 'E-mail', type: 'email', autoComplete: 'email' }]}
      onSuccess={() => 'If the address can be used, we sent an e-mail with the next steps.'}
    />
  );
}
