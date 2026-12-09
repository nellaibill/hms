import type {
  CreateRoleRequest as CreateRoleRequestDto,
  PaginationMeta,
  RoleListQuery as RoleListQueryDto,
  RoleResponse as RoleResponseDto,
  UpdateRoleRequest as UpdateRoleRequestDto,
} from '@hms/shared';
import { rolesApi } from '@/services/apiClient';
import type { Role, RoleFormValues, RoleListQuery } from './types';

export interface PagedRoles {
  items: Role[];
  meta: PaginationMeta;
}

/**
 * Real, database-backed repository (HMS.Modules.Identity). A role's permissions travel as its
 * granted keys (e.g. "patient-management.view") and stay that way here (ADR-234): the Roles
 * page switches keys on and off in that list, so a key it doesn't show is sent back as it came.
 */

function fromDto(dto: RoleResponseDto): Role {
  return {
    id: dto.id,
    name: dto.name,
    description: dto.description ?? '',
    status: dto.isActive ? 'Active' : 'Inactive',
    permissionKeys: [...new Set(dto.permissionKeys)],
    hiddenMenus: dto.hiddenMenus ?? [],
    createdAt: dto.createdAt,
    updatedAt: dto.updatedAt ?? dto.createdAt,
  };
}

function toRequestBody(values: RoleFormValues): CreateRoleRequestDto | UpdateRoleRequestDto {
  return {
    name: values.name,
    description: values.description || null,
    permissionKeys: [...new Set(values.permissionKeys)],
    hiddenMenus: values.hiddenMenus,
  };
}

function toListQueryDto(query: RoleListQuery): RoleListQueryDto {
  return {
    page: query.page,
    pageSize: query.pageSize,
    sort: query.sort,
    search: query.search,
    isActive: query.status === undefined ? undefined : query.status === 'Active',
  };
}

export async function listRoles(query: RoleListQuery): Promise<PagedRoles> {
  const paged = await rolesApi.getRoles(toListQueryDto(query));
  return {
    items: paged.items.map(fromDto),
    meta: paged.meta,
  };
}

export async function getRoleById(id: string): Promise<Role> {
  const dto = await rolesApi.getRoleById(id);
  return fromDto(dto);
}

export async function createRole(values: RoleFormValues): Promise<Role> {
  const created = await rolesApi.createRole(toRequestBody(values));

  // CreateRoleRequest has no status field yet — Role.Create() always creates as Active, so
  // a follow-up call is only needed when Inactive was actually requested.
  if (values.status === 'Inactive') {
    const deactivated = await rolesApi.deactivateRole(created.id);
    return fromDto(deactivated);
  }

  return fromDto(created);
}

export async function updateRole(id: string, values: RoleFormValues): Promise<Role> {
  await rolesApi.updateRole(id, toRequestBody(values));

  // UpdateRoleRequest doesn't carry status either — apply it via the dedicated
  // activate/deactivate endpoints. Both are no-ops server-side if the role is already in
  // the requested state, so calling unconditionally here is safe regardless of prior status.
  const result = values.status === 'Active' ? await rolesApi.activateRole(id) : await rolesApi.deactivateRole(id);

  return fromDto(result);
}
