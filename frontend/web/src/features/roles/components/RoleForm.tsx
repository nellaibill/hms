import { useState } from 'react';
import { useForm } from 'react-hook-form';
import { Button } from '@/components/ui/button';
import { RoleInfoCard } from './RoleInfoCard';
import { RolePermissionsEditor } from './RolePermissionsEditor';
import { countGrantedPermissions } from '../permissionCatalog';
import type { RoleFormValues } from '../types';

interface RoleFormProps {
  mode: 'create' | 'edit' | 'view';
  defaultValues: RoleFormValues;
  isSubmitting?: boolean;
  onSubmit: (values: RoleFormValues) => void;
  onCancel: () => void;
}

export function RoleForm({ mode, defaultValues, isSubmitting, onSubmit, onCancel }: RoleFormProps) {
  const readOnly = mode === 'view';
  const {
    register,
    control,
    handleSubmit,
    watch,
    setValue,
    formState: { errors },
  } = useForm<RoleFormValues>({ defaultValues });
  // Tracked separately from react-hook-form's own errors — `permissionKeys` is a list the
  // sections switch keys in and out of, not a leaf field.
  const [permissionsError, setPermissionsError] = useState<string | null>(null);

  const permissionKeys = watch('permissionKeys');
  const hiddenMenus = watch('hiddenMenus');

  function handlePermissionKeysChange(keys: string[]) {
    setValue('permissionKeys', keys, { shouldDirty: true });
    setPermissionsError(null);
  }

  function handleHiddenMenusChange(menus: string[]) {
    setValue('hiddenMenus', menus, { shouldDirty: true });
  }

  // Backend rejects a role with zero granted permissions — catch it here with a clear
  // message instead of letting it fail opaquely after a round trip to the API.
  function handleValidatedSubmit(values: RoleFormValues) {
    if (countGrantedPermissions(values.permissionKeys).granted === 0) {
      setPermissionsError('Select at least one permission before saving.');
      return;
    }
    onSubmit(values);
  }

  return (
    // Full page width (ADR-234): the role's details across the top, its sections below.
    <form onSubmit={handleSubmit(handleValidatedSubmit)} noValidate className="flex w-full flex-col gap-5">
      <RoleInfoCard register={register} control={control} errors={errors} readOnly={readOnly} />
      {permissionsError && (
        <p role="alert" className="text-sm text-destructive">
          {permissionsError}
        </p>
      )}
      <RolePermissionsEditor
        permissionKeys={permissionKeys}
        hiddenMenus={hiddenMenus}
        onPermissionKeysChange={handlePermissionKeysChange}
        onHiddenMenusChange={handleHiddenMenusChange}
        readOnly={readOnly}
      />

      {!readOnly && (
        <div className="sticky bottom-0 z-10 -mx-4 flex justify-end gap-3 border-t border-border bg-background/95 px-4 py-3 backdrop-blur supports-[backdrop-filter]:bg-background/80">
          <Button type="button" variant="outline" onClick={onCancel}>
            Cancel
          </Button>
          <Button type="submit" disabled={isSubmitting}>
            {isSubmitting ? 'Saving…' : 'Save'}
          </Button>
        </div>
      )}
    </form>
  );
}
