import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../core/models.dart';
import '../bookings/booking_widgets.dart';
import '../common/widgets.dart';
import 'admin_api.dart';

/// Every ride dispatch has sent, with its driver and status.
class BookingsScreen extends ConsumerStatefulWidget {
  const BookingsScreen({super.key});

  @override
  ConsumerState<BookingsScreen> createState() => _BookingsScreenState();
}

class _BookingsScreenState extends ConsumerState<BookingsScreen> {
  BookingStatus? _status;
  final _list = GlobalKey<PagedSearchListState<Booking>>();

  @override
  Widget build(BuildContext context) {
    final l = context.l10n;
    final f = Fmt.of(context);
    return PagedSearchList<Booking>(
      key: _list,
      header: SingleChildScrollView(
        scrollDirection: Axis.horizontal,
        padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 4),
        child: Row(children: [
          for (final s in [null, ...BookingStatus.values])
            Padding(
              padding: const EdgeInsetsDirectional.only(end: 8),
              child: ChoiceChip(
                label: Text(s == null ? l.all : bookingStatusLabel(context, s)),
                selected: _status == s,
                onSelected: (_) {
                  setState(() => _status = s);
                  _list.currentState?.reload();
                },
              ),
            ),
        ]),
      ),
      fetch: (page, search) => ref.read(adminApiProvider).bookings(page, search, status: _status),
      itemBuilder: (context, b) => ExpansionTile(
        title: Text('${f.dateTime(b.pickupTime)} · ${b.driverName}'),
        subtitle: Text('#${b.reference} · ${bookingStatusLabel(context, b.status)}'),
        childrenPadding: const EdgeInsets.fromLTRB(16, 0, 16, 16),
        expandedCrossAxisAlignment: CrossAxisAlignment.start,
        children: [
          BookingDetails(booking: b),
          const SizedBox(height: 8),
          if (b.acceptedAt != null) Text('${l.rideAccepted}: ${f.dateTime(b.acceptedAt)}'),
          if (b.completedAt != null) Text('${l.rideFinished}: ${f.dateTime(b.completedAt)}'),
          if (b.vehiclePlateNo != null) Text('${l.vehicle}: ${b.vehiclePlateNo}'),
        ],
      ),
    );
  }
}
