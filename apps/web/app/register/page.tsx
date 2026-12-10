'use client';

import Link from 'next/link';
import { AuthForm } from '@/components/AuthForm';

export default function RegisterPage() {
  return (
    <AuthForm
      title="Create your account"
      intro="We will e-mail you a link. You choose your password after opening it."
      path="/api/v1/auth/register"
      submitLabel="Create account"
      fields={[
        { name: 'displayName', label: 'Name', autoComplete: 'name' },
        { name: 'email', label: 'E-mail', type: 'email', autoComplete: 'email' },
      ]}
      onSuccess={() => 'Check your inbox. If the address can be used, we sent an e-mail with the next steps.'}
      footer={<>Already have an account? <Link href="/login" className="underline">Sign in</Link></>}
    />
  );
}
