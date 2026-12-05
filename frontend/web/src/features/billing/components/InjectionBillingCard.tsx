import { Droplet } from 'lucide-react';
import { useAllActiveConsultants } from '../hooks/useAllActiveConsultants';
import { useDiagnosticTestServices } from '../hooks/useDiagnosticTestServices';
import { SimpleServiceBillingCard } from './SimpleServiceBillingCard';

interface InjectionBillingCardProps {
  expanded: boolean;
  onToggle: () => void;
  hasError: boolean;
  defaultConsultantId?: string;
  onConsultantSelected?: (consultantId: string) => void;
}

/** Each injection row picks its consultant, as a Radiology row does (ADR-191). */
export function InjectionBillingCard(props: InjectionBillingCardProps) {
  const { services, isLoading } = useDiagnosticTestServices('Injection');
  const { consultants } = useAllActiveConsultants();

  return (
    <SimpleServiceBillingCard
      category="injection"
      title="Injection Billing"
      description="Injections (IM/SC/ID, IV, drip, transfusion…) administered during this visit."
      icon={<Droplet className="h-5 w-5" />}
      services={services}
      consultants={consultants}
      isLoadingServices={isLoading}
      {...props}
    />
  );
}
