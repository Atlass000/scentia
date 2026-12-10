import { Suspense } from 'react';
import { UsersAdmin } from '@/components/admin/UsersAdmin';

export default function AdminUsersPage() {
  return <Suspense fallback={null}><UsersAdmin /></Suspense>;
}
