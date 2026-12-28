import { updateDischargeSummarySchema, type ApiError, type DischargeSummary, type DischargeSummaryFormValues } from '@hms/shared';
import { zodResolver } from '@hookform/resolvers/zod';
import { useEffect, useState } from 'react';
import { get, useForm, type FieldPath } from 'react-hook-form';
import { toFormValues } from '../mapDischargeSummaryForm';
import { resolveReportHeader, toTypedHeader, type ReportHeaderText } from '../reportHeader';

type FieldName = FieldPath<DischargeSummaryFormValues>;

/** "ReportHeader.WardBed" / "Medications[0].Route" → the form's own field name. */
function toFieldName(serverField: string): FieldName {
  return serverField
    .split('.')
    .map((part) => part.charAt(0).toLowerCase() + part.slice(1))
    .join('.') as FieldName;
}

export interface DepartmentSummaryFormProps {
  summary: DischargeSummary;
  /** The patient and admission details as the records have them — see useRecordsReportHeader. */
  recordsHeader: ReportHeaderText;
  isSubmitting: boolean;
  apiError: ApiError | null;
  onSave: (values: DischargeSummaryFormValues) => void;
}

/** What a department's own form (ADR-283, ADR-284) has in common: the patient and admission
 * details start as the records have them, what is typed over them is kept on this summary alone,
 * and the API's validation messages land beside their boxes. */
export function useDepartmentSummaryForm(
  { summary, recordsHeader, apiError, onSave }: DepartmentSummaryFormProps,
  headerLabels: Record<keyof ReportHeaderText, string>,
  initialValues: (values: DischargeSummaryFormValues) => DischargeSummaryFormValues = (values) => values,
) {
  // The records as this form was opened with them: a background refetch must not make an
  // untouched detail look edited.
  const [openedWith] = useState(recordsHeader);
  const form = useForm<DischargeSummaryFormValues>({
    resolver: zodResolver(updateDischargeSummarySchema),
    defaultValues: initialValues({ ...toFormValues(summary), reportHeader: resolveReportHeader(summary.reportHeader, openedWith) }),
  });
  const {
    register,
    setError,
    formState: { errors },
  } = form;

  useEffect(() => {
    for (const issue of apiError?.validationErrors ?? []) {
      setError(toFieldName(issue.field), { type: 'server', message: issue.message });
    }
  }, [apiError, setError]);

  function field(name: FieldName) {
    return { id: name.replaceAll('.', '-'), registration: register(name), error: get(errors, name)?.message as string | undefined };
  }

  return {
    form,
    field,
    headerField: (key: keyof ReportHeaderText) => ({ label: headerLabels[key], ...field(`reportHeader.${key}`) }),
    onSubmit: form.handleSubmit((values) => onSave({ ...values, reportHeader: toTypedHeader(values.reportHeader, openedWith) })),
    generalError: apiError && !apiError.validationErrors ? apiError.message : null,
  };
}
