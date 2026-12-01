import { MembershipSelector } from '@/components/membership-selector';

export default function MembershipsPage() {
  return <section className="page-content"><p className="eyebrow">YOUR WORKSPACES</p><h1>Choose your gym</h1><p className="page-description">You are signed in. Choose an available membership to enter its workspace. Switching does not change your account or grant access.</p><div className="account-details"><MembershipSelector /></div></section>;
}
