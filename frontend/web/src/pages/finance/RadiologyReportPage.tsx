import { Radiation } from 'lucide-react';
import { CategoryProfitReportPage } from '@/features/reports';

export default function RadiologyReportPage() {
  return (
    <CategoryProfitReportPage
      billingType="Radiology"
      title="Radiology Report"
      description="The doctor's share, profit and margin for every billed Radiology study in the selected period."
      icon={Radiation}
    />
  );
}
