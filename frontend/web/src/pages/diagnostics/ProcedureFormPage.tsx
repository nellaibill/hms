import { ApiError } from '@hms/shared';
import { Loader2, Stethoscope } from 'lucide-react';
import { useNavigate, useParams } from 'react-router-dom';
import { PageBanner } from '@/components/PageBanner';
import { useAuth } from '@/features/auth/AuthContext';
import { RequirePermission } from '@/features/auth/RequirePermission';
import { REFERENCE_DATA_SWITCHES } from '@/features/auth/superAdminSwitches';
import { useCreateMasterMutation, useMasterQuery, useUpdateMasterMutation } from '@/features/masters';
import { ProcedureForm } from '@/features/priceList/components/ProcedureForm';
import { toProcedureFormValues, toProcedureRequest, type ProcedureFormValues } from '@/features/priceList/procedureForm';
import { priceListPath } from '@/features/priceList/priceListRows';

interface ProcedureFormPageProps {
  mode: 'create' | 'edit';
}

const BACK_TO = priceListPath('procedures');

/**
 * Price List → Procedures → Add / Edit (ADR-169): a procedure's own screen, laid out like a
 * radiology service's, with its doctor's share, running cost and profit. Procedures are
 * Diagnostic Test master records, so it saves through the Masters API and needs the same
 * permission the Masters screens do.
 */
export default function ProcedureFormPage({ mode }: ProcedureFormPageProps) {
  const { id } = useParams<{ id: string }>();
  const navigate = useNavigate();
  const isEdit = mode === 'edit';
  // ADR-236: the Hospital Reference Data switch adds and edits procedures too (the Masters API takes it).
  const { hasPermission } = useAuth();
  const recordQuery = useMasterQuery('diagnosticTest', isEdit ? id : undefined);
  const createMutation = useCreateMasterMutation('diagnosticTest');
  const updateMutation = useUpdateMasterMutation('diagnosticTest');
  const mutation = isEdit ? updateMutation : createMutation;
  const record = recordQuery.data;

  if (isEdit && recordQuery.isPending) {
    return (
      <div className="flex flex-1 items-center justify-center gap-2 p-6 text-sm text-muted-foreground">
        <Loader2 className="h-4 w-4 animate-spin" />
        Loading procedure…
      </div>
    );
  }

  if (isEdit && (recordQuery.isError || !record || record.serviceType !== 'Procedure')) {
    return (
      <div className="p-6">
        <p role="alert" className="rounded-md bg-destructive/10 px-3 py-2 text-sm text-destructive">
          Procedure not found.
        </p>
      </div>
    );
  }

  function handleSubmit(values: ProcedureFormValues) {
    const onSuccess = () => navigate(BACK_TO);
    if (isEdit) {
      updateMutation.mutate({ id: id as string, values: toProcedureRequest(values, record) }, { onSuccess });
    } else {
      createMutation.mutate(toProcedureRequest(values), { onSuccess });
    }
  }

  return (
    <RequirePermission permission={hasPermission(REFERENCE_DATA_SWITCHES['price-list']) ? REFERENCE_DATA_SWITCHES['price-list'] : isEdit ? 'identity-administration.edit' : 'identity-administration.create'}>
      <div className="flex flex-1 flex-col">
        <PageBanner
          icon={Stethoscope}
          title={isEdit ? String(record?.name ?? '') : 'Add procedure'}
          subtitle={isEdit ? 'Procedure — update its price and costs.' : "Procedure — its price, the doctor's share and the running cost."}
          backTo={BACK_TO}
          backLabel="Back to Price List"
        />

        <div className="flex flex-1 flex-col gap-6 p-4 sm:p-6 lg:p-8">
          <ProcedureForm
            defaultValues={record ? toProcedureFormValues(record) : undefined}
            submitLabel={isEdit ? 'Save changes' : 'Add procedure'}
            isSubmitting={mutation.isPending}
            apiError={mutation.error instanceof ApiError ? mutation.error : null}
            onSubmit={handleSubmit}
            onCancel={() => navigate(BACK_TO)}
          />
        </div>
      </div>
    </RequirePermission>
  );
}
