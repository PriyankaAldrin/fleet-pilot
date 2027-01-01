import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../core/models.dart';
import '../common/widgets.dart';
import 'bookings_controller.dart';

String bookingStatusLabel(BuildContext context, BookingStatus s) {
  final l = context.l10n;
  return switch (s) {
    BookingStatus.assigned => l.rideNew,
    BookingStatus.accepted => l.rideAccepted,
    BookingStatus.completed => l.rideFinished,
    BookingStatus.cancelled => l.rideCancelled,
  };
}

/// Pickup, drop-off and passenger, shared by the driver's card and the admin's list.
class BookingDetails extends StatelessWidget {
  const BookingDetails({super.key, required this.booking});

  final Booking booking;

  @override
  Widget build(BuildContext context) {
    final b = booking;
    final passenger = [b.passengerName, b.passengerPhone].nonNulls.where((s) => s.isNotEmpty).join(' · ');
    return Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
      _line(Icons.trip_origin, b.pickupLocation),
      if (b.dropoffLocation?.isNotEmpty ?? false) _line(Icons.place_outlined, b.dropoffLocation!),
      if (passenger.isNotEmpty || b.passengers != null)
        _line(Icons.person_outline, [if (passenger.isNotEmpty) passenger, if (b.passengers != null) '× ${b.passengers}'].join(' ')),
      if (b.notes?.isNotEmpty ?? false) _line(Icons.notes, b.notes!),
    ]);
  }

  Widget _line(IconData icon, String text) => Padding(
        padding: const EdgeInsets.only(top: 6),
        child: Row(crossAxisAlignment: CrossAxisAlignment.start, children: [
          Icon(icon, size: 20),
          const SizedBox(width: 8),
          Expanded(child: SelectableText(text)),
        ]),
      );
}

/// The driver's open rides, with Accept and Finish.
class DriverRides extends ConsumerWidget {
  const DriverRides({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final l = context.l10n;
    final rides = ref.watch(bookingsProvider);
    ref.listen(bookingsProvider, (before, now) {
      final known = before?.value?.map((b) => b.id).toSet();
      final list = now.value;
      if (known == null || list == null) return;
      if (list.any((b) => b.status == BookingStatus.assigned && !known.contains(b.id))) {
        SystemSound.play(SystemSoundType.alert);
        HapticFeedback.heavyImpact();
        showMessage(context, l.newRideReceived);
      }
    });
    return Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
      Text(l.myRides, style: Theme.of(context).textTheme.titleMedium),
      const SizedBox(height: 8),
      ...switch (rides) {
        AsyncValue(:final value?) when value.isEmpty => [Text(l.noRides)],
        AsyncValue(:final value?) => [for (final b in value) _RideCard(key: ValueKey(b.id), booking: b)],
        AsyncError(:final error) => [ErrorView(error: error, onRetry: () => ref.invalidate(bookingsProvider))],
        _ => [const Center(child: CircularProgressIndicator())],
      },
    ]);
  }
}

class _RideCard extends ConsumerStatefulWidget {
  const _RideCard({super.key, required this.booking});

  final Booking booking;

  @override
  ConsumerState<_RideCard> createState() => _RideCardState();
}

class _RideCardState extends ConsumerState<_RideCard> {
  bool _busy = false;

  Future<void> _act() async {
    final l = context.l10n;
    final b = widget.booking;
    final rides = ref.read(bookingsProvider.notifier);
    final isNew = b.status == BookingStatus.assigned;
    if (!isNew && !await confirmDialog(context, title: l.finishRide, message: l.finishRideConfirm, action: l.finishRide)) return;
    if (!mounted) return;
    // The card goes away when the ride is finished, so keep what is needed to show the result.
    final screen = Scaffold.of(context).context;
    setState(() => _busy = true);
    try {
      await (isNew ? rides.accept(b) : rides.finish(b));
      if (screen.mounted) showMessage(screen, isNew ? l.rideAccepted : l.rideFinished);
    } catch (e) {
      if (screen.mounted) showError(screen, e);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final l = context.l10n;
    final b = widget.booking;
    final isNew = b.status == BookingStatus.assigned;
    final scheme = Theme.of(context).colorScheme;
    return Card(
      color: isNew ? scheme.tertiaryContainer : null,
      child: Padding(
        padding: const EdgeInsets.all(16),
        child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: [
          Row(children: [
            Expanded(child: Text(Fmt.of(context).dateTime(b.pickupTime), style: Theme.of(context).textTheme.titleMedium)),
            Text(bookingStatusLabel(context, b.status)),
          ]),
          Text('#${b.reference}'),
          BookingDetails(booking: b),
          const SizedBox(height: 12),
          FilledButton(
            style: FilledButton.styleFrom(minimumSize: const Size.fromHeight(48)),
            onPressed: _busy ? null : _act,
            child: Text(isNew ? l.acceptRide : l.finishRide),
          ),
        ]),
      ),
    );
  }
}
