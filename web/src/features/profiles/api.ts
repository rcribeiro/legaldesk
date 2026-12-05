import type { ProfileRef } from "@/auth/access";

/** Shapes of the Profiles API (src/Platform/Identity/Api/AccessEndpoints.cs). */
export type PermissionArea = "Administration" | "Registers" | "Billing" | "Time" | "TimeExemptions";

export type PermissionDefinition = { key: string; area: PermissionArea };

export type Profile = {
  id: string;
  version: number;
  name: string;
  description: string | null;
  builtInKey: string | null;
  isDefault: boolean;
  allPermissions: boolean;
  locked: boolean;
  permissions: string[];
  users: number;
  /** On the default Profile: Users who hold none and act with it. */
  implicitUsers: number;
  updatedBy: string;
  updatedAt: string;
};

export type TenantUser = {
  login: string;
  name: string | null;
  email: string | null;
  lastSeenAt: string | null;
  version: number;
  /** Their sign-in account carries the firm's administrator role: they always hold the Administrator Profile. */
  signInAdministrator: boolean;
  profiles: ProfileRef[];
};

/** A keyset page (ADR-0048): `next` is the cursor of the next page (after=), null on the last one. */
export type UserPage = { items: TenantUser[]; total: number | null; next: string | null; pageSize: number };

export type AccessChangeKind =
  "ProfileCreated" | "ProfileChanged" | "ProfileDeleted" | "UserProfilesChanged" | "ActiveProfileSwitched";

export type AccessChange = {
  id: string;
  occurredAt: string;
  changedBy: string;
  kind: AccessChangeKind;
  profileId: string | null;
  profileName: string | null;
  login: string | null;
  detail: string | null;
  /** Why it changed when it wasn't this screen, e.g. `workflow-template:small-firm@1`. */
  source?: string | null;
};

/** A keyset page (ADR-0048): `next` is the cursor of the next page (after=), null on the last one. */
export type AccessChangePage = { items: AccessChange[]; total: number | null; next: string | null; pageSize: number };

export const AREAS: PermissionArea[] = ["Administration", "Registers", "Billing", "Time", "TimeExemptions"];
