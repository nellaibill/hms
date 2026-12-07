/**
 * What the signed-in user may do in the Laboratory Workflow (ADR-215). The working steps take
 * either Diagnostics Create / Edit or the lab's own Laboratory Workflow Create / Edit, which a
 * Lab Technician gets without being able to edit tests and prices in Masters. The server
 * checks the same pairs (LabPermissions.cs).
 */
export function labAccess(hasPermission: (key: string) => boolean) {
  return {
    /** Collect samples and enter / save results. */
    canEnterResults: hasPermission('diagnostics.create') || hasPermission('laboratory.create'),
    /** Verify, send back for correction, generate and release reports, save reference ranges. */
    canVerify: hasPermission('diagnostics.edit') || hasPermission('laboratory.edit'),
  };
}
