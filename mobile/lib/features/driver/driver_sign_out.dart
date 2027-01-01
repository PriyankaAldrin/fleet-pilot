import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../auth/auth_controller.dart';
import '../common/widgets.dart';
import '../odometer/capture_odometer_screen.dart';
import 'driver_shift_controller.dart';

/// Signs out. A driver on a shift records the closing odometer first, which also sets the out time.
Future<void> signOutWithOdometer(BuildContext context, WidgetRef ref) async {
  final l = context.l10n;
  final auth = ref.read(authControllerProvider.notifier);
  if (ref.read(currentUserProvider)?.isAdmin ?? true) return auth.signOut();

  final shifts = ref.read(driverShiftProvider.notifier);
  try {
    await ref.read(driverShiftProvider.future);
    await shifts.refresh();
    if (!context.mounted) return;
    final shift = ref.read(driverShiftProvider).value?.current;
    if (shift != null) {
      final capture = await CaptureOdometerScreen.open(context, title: l.odometerSignOutTitle, minKm: shift.startKm);
      if (capture == null) return; // still signed in and on shift
      await shifts.endShift(capture);
    }
    if (!context.mounted) return;
    // Readings that are still on the phone can only be sent while this driver is signed in.
    if (ref.read(driverShiftProvider).value?.pending.isNotEmpty ?? false) {
      showMessage(context, l.signOutAfterSync, error: true);
      return;
    }
    await auth.signOut();
  } catch (e) {
    if (context.mounted) showError(context, e);
  }
}
