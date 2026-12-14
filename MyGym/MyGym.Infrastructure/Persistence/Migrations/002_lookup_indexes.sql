CREATE INDEX draft_actor_revision ON drafts(actor,revision DESC);
CREATE INDEX equipment_gym_archive ON equipment(gym,archived,id);
CREATE INDEX booking_slot_seat ON bookings(slot,holds);
