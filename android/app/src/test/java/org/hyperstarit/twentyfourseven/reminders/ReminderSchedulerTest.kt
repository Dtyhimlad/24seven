package org.hyperstarit.twentyfourseven.reminders

import android.app.AlarmManager
import android.app.NotificationManager
import android.content.Context
import androidx.room.Room
import androidx.test.core.app.ApplicationProvider
import java.time.Clock
import kotlinx.coroutines.flow.first
import kotlinx.coroutines.runBlocking
import org.hyperstarit.twentyfourseven.data.db.CalendarEntity
import org.hyperstarit.twentyfourseven.data.db.EventData
import org.hyperstarit.twentyfourseven.data.db.EventEntity
import org.hyperstarit.twentyfourseven.data.db.AppDatabase
import org.hyperstarit.twentyfourseven.data.db.Reminder
import org.hyperstarit.twentyfourseven.data.db.TaskData
import org.hyperstarit.twentyfourseven.data.db.TaskEntity
import org.junit.After
import org.junit.Assert.assertEquals
import org.junit.Before
import org.junit.Test
import org.junit.runner.RunWith
import org.robolectric.RobolectricTestRunner
import org.robolectric.Shadows.shadowOf
import org.robolectric.annotation.Config

@RunWith(RobolectricTestRunner::class)
// A plain Application: the real one reschedules reminders on start, in the background, writing the
// same prefs and alarms as the test (that race made this test fail now and then on CI).
@Config(sdk = [35], application = android.app.Application::class)
class ReminderSchedulerTest {
    private val context: Context = ApplicationProvider.getApplicationContext()
    private lateinit var db: AppDatabase
    private lateinit var prefs: ReminderPrefs
    private lateinit var scheduler: ReminderScheduler
    private val alarms get() = shadowOf(context.getSystemService(AlarmManager::class.java)).scheduledAlarms
    // A fixed moment (the one a CI run once failed at), so no test depends on the wall clock.
    private val now = java.time.Instant.parse("2026-11-25T20:55:44.551Z").toEpochMilli()
    private val clock = Clock.fixed(java.time.Instant.ofEpochMilli(now), java.time.ZoneOffset.UTC)

    @Before
    fun setUp() = runBlocking {
        db = Room.inMemoryDatabaseBuilder(context, AppDatabase::class.java).allowMainThreadQueries().build()
        prefs = ReminderPrefs(context)
        // Each test states the prefs it starts from: an earlier test's asynchronous write (turned
        // off, then on again) can still be on its way to the file when this one loads it.
        prefs.enabled = true
        prefs.scheduled = emptySet()
        prefs.kept = emptySet()
        prefs.briefingOn = false
        prefs.briefingShown = null
        prefs.pruneKeptLater(emptySet(), 0)
        scheduler = ReminderScheduler(context, db, prefs, clock)
        db.calendars().upsert(listOf(CalendarEntity("cal", "a", "P", null, null, null, emptyList(), false, 0, "1")))
    }

    @After
    fun tearDown() = db.close()

    private suspend fun event(id: String, startsIn: Long, reminders: List<Reminder>, rule: String? = null) = db.events().upsert(
        listOf(
            EventEntity(
                EventData(
                    id, "a", "cal", id, null, null, null, null, now + startsIn, now + startsIn + 3_600_000, false, "UTC", rule,
                    emptyList(), reminders, emptyList(), null, null, "1",
                ),
            ),
        ),
    )

    @Test
    fun upcomingReminders_GetExactAlarms_AndGoneOnesAreCancelled() = runBlocking {
        event("a", 2 * 3_600_000L, listOf(Reminder(10, "WebPush"), Reminder(30, "Email")))
        event("b", 3 * 3_600_000L, listOf(Reminder(5, "WebPush")))
        scheduler.reschedule()
        assertEquals(2, alarms.size)
        assertEquals(now + 2 * 3_600_000L - 10 * 60_000L, alarms.minOf { it.triggerAtTime })

        db.events().deleteServer("a", listOf("b"))
        scheduler.reschedule()
        assertEquals(1, alarms.size)
    }

    @Test
    fun aRepeatingSeries_IsSetForTheComingDays_Only() = runBlocking {
        event("daily", 3_600_000L, listOf(Reminder(0, "WebPush")), rule = "FREQ=DAILY")
        scheduler.reschedule()
        assertEquals(ReminderScheduler.HORIZON_DAYS.toInt(), alarms.size) // today's and the next days' up to the horizon
    }

    @Test
    fun turnedOff_NothingRings() = runBlocking {
        event("a", 3_600_000L, listOf(Reminder(10, "WebPush")))
        prefs.enabled = false
        scheduler.reschedule()
        assertEquals(0, alarms.size)
        prefs.enabled = true
    }

    @Test
    fun oneThatAlreadyRang_IsNotSetAgain() = runBlocking {
        event("a", 3_600_000L, listOf(Reminder(10, "WebPush")))
        scheduler.reschedule()
        if (prefs.scheduled.isEmpty()) {
            throw AssertionError(
                "DIAG nothing scheduled: enabled=${prefs.enabled} fired=${prefs.fired()} events=${db.events().observeLive().first().map { it.data.id to it.data.start }} " +
                    "calendars=${db.calendars().observeAll().first().map { it.id }} zone=${java.time.ZoneId.systemDefault()} alarms=${alarms.size}",
            )
        }
        prefs.markFired(prefs.scheduled.single(), now)
        scheduler.reschedule()
        assertEquals(0, alarms.size)
    }

    private val notifications get() = shadowOf(context.getSystemService(NotificationManager::class.java)).allNotifications

    private suspend fun keptTask(due: Long, status: String = "NeedsAction") {
        db.tasks().upsert(listOf(TaskEntity(TaskData("t", "a", "cal", "Taxes", null, due, false, "UTC", status, null, "high", null, 0, emptyList(), "1"))))
        db.keptTasks().set("a", "t", true)
    }

    @Test
    fun keptTask_ShowsOnItsDay_ComesBackAfterASwipe_AndGoesWhenDone() = runBlocking {
        keptTask(now - 3_600_000L) // due an hour ago, today
        scheduler.reschedule()
        assertEquals(1, notifications.size)
        assertEquals(0, alarms.size)

        prefs.setKeptLater("k:a:t", now + 30 * 60_000L) // swiped away
        KeptTaskNotifications.cancel(context, "k:a:t")
        scheduler.reschedule()
        assertEquals(0, notifications.size)
        assertEquals(now + 30 * 60_000L, alarms.single().triggerAtTime)

        keptTask(now - 3_600_000L, status = "Completed")
        scheduler.reschedule()
        assertEquals(0, notifications.size)
        assertEquals(0, alarms.size)
    }

    @Test
    fun keptTask_DueLater_WaitsForItsTime_AndUnmarked_IsLetGo() = runBlocking {
        keptTask(now + 2 * 86_400_000L)
        scheduler.reschedule()
        assertEquals(0, notifications.size)
        assertEquals(now + 2 * 86_400_000L, alarms.single().triggerAtTime)

        db.keptTasks().set("a", "t", false)
        scheduler.reschedule()
        assertEquals(0, alarms.size)
    }

    @Test
    fun briefing_On_SetsItsDailyAlarm_Off_CancelsIt() = runBlocking {
        prefs.briefingOn = true
        prefs.briefingTime = java.time.LocalTime.of(6, 30)
        scheduler.reschedule()
        assertEquals(1, alarms.size)
        prefs.briefingOn = false
        scheduler.reschedule()
        assertEquals(0, alarms.size)
    }
}
