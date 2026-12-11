package org.hyperstarit.twentyfourseven.reminders

import org.hyperstarit.twentyfourseven.calendar.byKey
import android.annotation.SuppressLint
import android.app.AlarmManager
import android.app.PendingIntent
import android.content.Context
import android.content.Intent
import androidx.core.net.toUri
import java.time.Clock
import java.time.LocalDate
import java.time.ZoneId
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.flow.first
import kotlinx.coroutines.sync.Mutex
import kotlinx.coroutines.sync.withLock
import kotlinx.coroutines.withContext
import org.hyperstarit.twentyfourseven.briefing.BriefingPlanner
import org.hyperstarit.twentyfourseven.calendar.DateRange
import org.hyperstarit.twentyfourseven.calendar.Occurrences
import org.hyperstarit.twentyfourseven.data.db.AppDatabase
import org.hyperstarit.twentyfourseven.data.db.CalendarEntity
import org.hyperstarit.twentyfourseven.data.db.TaskData
import org.hyperstarit.twentyfourseven.data.db.scopedKey

/**
 * Keeps the phone's alarms in step with its data: after every sync and change, at app start, at
 * boot and when the clock or zone changes. Alarms are exact (calendar apps may use
 * USE_EXACT_ALARM) and wake the device; the next [HORIZON_DAYS] days are set, at most [MAX_ALARMS]
 * (Android caps an app's alarms), and the periodic sync keeps the horizon moving.
 */
class ReminderScheduler(
    private val context: Context,
    private val db: AppDatabase,
    private val prefs: ReminderPrefs,
    private val clock: Clock,
) {
    private val mutex = Mutex()
    private val alarms = context.getSystemService(AlarmManager::class.java)

    suspend fun reschedule() = mutex.withLock {
        withContext(Dispatchers.Default) {
            val now = clock.millis()
            val zone = ZoneId.systemDefault()
            val calendars = db.calendars().observeAll().first().byKey()
            val tasks = db.tasks().observeLive().first().map { it.data }
            keepTasks(tasks, calendars, now, zone)
            if (prefs.briefingOn) {
                setAlarm(briefingIntent(), BriefingPlanner.nextAt(now, prefs.briefingTime, prefs.briefingShown, zone))
            } else {
                cancelAlarm(briefingIntent())
            }
            val planned = if (prefs.enabled) plan(tasks, calendars, now, zone) else emptyList()
            val fired = prefs.fired()
            val keep = HashSet<String>()
            for (r in planned) {
                if (r.key in fired) continue
                // One missed while the phone was off (or the alarm late) still rings, at once.
                set(r, maxOf(r.at, now + 1_000))
                keep += r.key
            }
            prefs.scheduled.filter { it !in keep }.forEach(::cancel)
            prefs.scheduled = keep
        }
    }

    /**
     * Kept tasks ("Keep reminding me", independent of [ReminderPrefs.enabled]): up on screen while
     * their time is on, else an alarm for when it begins (their day, or the end of a swipe or
     * snooze); taken down when one drops out (done, deleted, no longer kept or dated).
     */
    private suspend fun keepTasks(tasks: List<TaskData>, calendars: Map<String, CalendarEntity>, now: Long, zone: ZoneId) {
        val kept = db.keptTasks().observeAll().first().map { scopedKey(it.accountId, it.taskId) }.toSet()
        val items = if (kept.isEmpty()) emptyList() else ReminderPlanner.planKept(tasks, kept, calendars, zone)
        val later = prefs.keptLater()
        val current = HashSet<String>()
        for (k in items) {
            current += k.key
            val at = ReminderPlanner.nextShow(k, maxOf(now, later[k.key] ?: 0))
            if (at <= now + 1_000) {
                cancelKept(k.key)
                KeptTaskNotifications.show(context, k, now)
            } else {
                KeptTaskNotifications.cancel(context, k.key)
                setAlarm(keptIntent(k.key), at)
            }
        }
        (prefs.kept - current).forEach {
            cancelKept(it)
            KeptTaskNotifications.cancel(context, it)
        }
        prefs.kept = current
        prefs.pruneKeptLater(current, now)
    }

    private fun briefingIntent() =
        Intent(context, ReminderReceiver::class.java).setAction(ReminderReceiver.ACTION_BRIEFING).setData("twentyfourseven://briefing".toUri())

    private fun cancelAlarm(intent: Intent) {
        PendingIntent.getBroadcast(context, 0, intent, PendingIntent.FLAG_NO_CREATE or PendingIntent.FLAG_IMMUTABLE)?.let {
            alarms.cancel(it)
            it.cancel()
        }
    }

    private fun keptIntent(key: String) =
        Intent(context, ReminderReceiver::class.java).setAction(ReminderReceiver.ACTION_KEPT_DUE).setData("twentyfourseven://kept/$key".toUri())

    private fun cancelKept(key: String) = cancelAlarm(keptIntent(key))

    private suspend fun plan(tasks: List<TaskData>, calendars: Map<String, CalendarEntity>, now: Long, zone: ZoneId): List<PlannedReminder> {
        val today = LocalDate.now(clock.withZone(zone))
        val occurrences = Occurrences.build(
            db.events().observeLive().first().map { it.data },
            db.events().observeLiveOverrides().first().map { it.data },
            calendars,
            db.categories().observeAll().first().byKey(),
            hiddenCalendars = emptySet(), // hiding a calendar from view doesn't silence it, as on the web
            range = DateRange(today.minusDays(2), today.plusDays(HORIZON_DAYS + 2)),
            zone = zone,
        )
        return ReminderPlanner.plan(occurrences, tasks, calendars, now - MISSED_GRACE, now + HORIZON_DAYS * 86_400_000L, zone)
            .take(MAX_ALARMS)
    }

    /** Snooze: the same reminder again in [minutes]. */
    fun snooze(intent: Intent, minutes: Int) {
        val key = intent.getStringExtra(ReminderReceiver.EXTRA_KEY) ?: return
        val again = Intent(intent).setAction(ReminderReceiver.ACTION_FIRE)
            .putExtra(ReminderReceiver.EXTRA_KEY, "$key:snooze")
            .setData("twentyfourseven://reminder/$key:snooze".toUri())
        setAlarm(again, clock.millis() + minutes * 60_000L)
    }

    private fun set(r: PlannedReminder, at: Long) = setAlarm(ReminderReceiver.fireIntent(context, r), at)

    // USE_EXACT_ALARM (a calendar app's, granted at install) covers it; canScheduleExactAlarms()
    // guards the case the system still says no.
    @SuppressLint("MissingPermission")
    private fun setAlarm(intent: Intent, at: Long) {
        val pending = PendingIntent.getBroadcast(context, 0, intent, PendingIntent.FLAG_UPDATE_CURRENT or PendingIntent.FLAG_IMMUTABLE)
        if (alarms.canScheduleExactAlarms()) {
            // Permission may be revoked between checking and scheduling.
            try {
                alarms.setExactAndAllowWhileIdle(AlarmManager.RTC_WAKEUP, at, pending)
                return
            } catch (_: SecurityException) { /* fall back to an inexact alarm */ }
        }
        alarms.setAndAllowWhileIdle(AlarmManager.RTC_WAKEUP, at, pending)
    }

    private fun cancel(key: String) {
        val intent = Intent(context, ReminderReceiver::class.java).setAction(ReminderReceiver.ACTION_FIRE).setData("twentyfourseven://reminder/$key".toUri())
        PendingIntent.getBroadcast(context, 0, intent, PendingIntent.FLAG_NO_CREATE or PendingIntent.FLAG_IMMUTABLE)?.let {
            alarms.cancel(it)
            it.cancel()
        }
    }

    companion object {
        const val HORIZON_DAYS = 8L
        const val MAX_ALARMS = 200
        /** A reminder this late (the phone was off) still rings; older ones are let go. */
        const val MISSED_GRACE = 15 * 60_000L
    }
}
