'use client';

import Link from 'next/link';
import { useSearchParams } from 'next/navigation';
import { Suspense } from 'react';
import { AuthForm } from '@/components/AuthForm';

function ResetForm() {
  const params = useSearchParams();
  return (
    <AuthForm
      title="Choose a new password"
      path="/api/v1/auth/reset-password"
      submitLabel="Set new password"
      extra={{ userId: params.get('userId'), token: params.get('token') }}
      fields={[{ name: 'newPassword', label: 'New password', type: 'password', autoComplete: 'new-password', hint: 'At least 12 characters.' }]}
      onSuccess={() => (
        <>
          Your password was changed. <Link href="/login" className="underline">Sign in</Link>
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
