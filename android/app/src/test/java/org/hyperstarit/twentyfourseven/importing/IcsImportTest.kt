package org.hyperstarit.twentyfourseven.importing

import androidx.room.Room
import androidx.test.core.app.ApplicationProvider
import java.time.Clock
import java.time.ZoneId
import kotlinx.coroutines.flow.first
import kotlinx.coroutines.runBlocking
import org.hyperstarit.twentyfourseven.data.db.AccountKind
import org.hyperstarit.twentyfourseven.data.db.AppDatabase
import org.hyperstarit.twentyfourseven.data.db.CalendarEntity
import org.hyperstarit.twentyfourseven.sync.LocalChanges
import org.hyperstarit.twentyfourseven.sync.Ops
import org.junit.After
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Before
import org.junit.Test
import org.junit.runner.RunWith
import org.robolectric.RobolectricTestRunner
import org.robolectric.annotation.Config

@RunWith(RobolectricTestRunner::class)
@Config(sdk = [35])
class IcsImportTest {
    private val berlin = ZoneId.of("Europe/Berlin")
    private lateinit var db: AppDatabase
    private lateinit var changes: LocalChanges

    private val file = """
        BEGIN:VCALENDAR
        VERSION:2.0
        METHOD:REQUEST
        BEGIN:VEVENT
        UID:series@x
        SUMMARY:Standup
        DTSTART;TZID=Europe/Berlin:20261207T090000
        DTEND;TZID=Europe/Berlin:20261207T091500
        RRULE:FREQ=WEEKLY;COUNT=5
        EXDATE;TZID=Europe/Berlin:20261214T090000
        ORGANIZER:mailto:boss@example.com
        ATTENDEE;PARTSTAT=NEEDS-ACTION:mailto:me@example.com
        BEGIN:VALARM
        ACTION:DISPLAY
        TRIGGER:-PT10M
        END:VALARM
        END:VEVENT
        BEGIN:VEVENT
        UID:series@x
        RECURRENCE-ID;TZID=Europe/Berlin:20261221T090000
        SUMMARY:Standup (late)
        DTSTART;TZID=Europe/Berlin:20261221T100000
        DTEND;TZID=Europe/Berlin:20261221T101500
        END:VEVENT
        BEGIN:VEVENT
        UID:holiday@x
        SUMMARY:Holiday
        DTSTART;VALUE=DATE:20261224
        DTEND;VALUE=DATE:20261227
        END:VEVENT
        BEGIN:VEVENT
        UID:gone@x
        STATUS:CANCELLED
        SUMMARY:Called off
        DTSTART:20261201T100000Z
        END:VEVENT
        BEGIN:VTODO
        UID:parent@x
        SUMMARY:Pack
        DUE;VALUE=DATE:20261223
        END:VTODO
        BEGIN:VTODO
        UID:child@x
        SUMMARY:Socks
        RELATED-TO:parent@x
        END:VTODO
        END:VCALENDAR
    """.trimIndent()

    private fun calendar(allowsTasks: Boolean = true) = CalendarEntity(
        id = "cal", accountId = "acc", name = "Home", color = null, timeZone = null, defaultCategoryId = null,
        defaultReminders = emptyList(), readOnly = false, sortOrder = 0, version = "1", allowsTasks = allowsTasks,
    )

    @Before
    fun setUp() {
        db = Room.inMemoryDatabaseBuilder(ApplicationProvider.getApplicationContext(), AppDatabase::class.java).allowMainThreadQueries().build()
        changes = LocalChanges(db, Clock.systemUTC()) {}
    }

    @After
    fun tearDown() = db.close()

    @Test
    fun `reads series, all-day events and tasks, skipping cancelled ones`() {
        val p = IcsImport.parse(file, berlin)
        assertNull(p.problem)
        assertEquals(listOf("Standup", "Holiday"), p.events.map { it.event.title })
        val standup = p.events[0]
        assertEquals("Europe/Berlin", standup.event.timeZone)
        assertEquals(1, standup.overrides.size)
        assertEquals(2, standup.event.exDates.size) // the deleted one and the edited one
        assertEquals(listOf(10), standup.event.reminders.map { it.minutesBefore })
        val holiday = p.events[1].event
        assertTrue(holiday.allDay)
        assertEquals(java.time.LocalDate.of(2026, 12, 26).toEpochDay() * 86_400_000L, holiday.end)
        assertEquals(listOf("Pack", "Socks"), p.tasks.map { it.task.title })
    }

    @Test
    fun `cancellations and garbage are refused`() {
        assertNotNull(IcsImport.parse(file.replace("METHOD:REQUEST", "METHOD:CANCEL")).problem)
        assertNotNull(IcsImport.parse("hello").problem)
        assertNotNull(IcsImport.parse("BEGIN:VCALENDAR\r\nEND:VCALENDAR\r\n").problem)
    }

    @Test
    fun `imports as plain copies with exclusions, edited occurrences and subtasks`() = runBlocking {
        val n = IcsImport.import(IcsImport.parse(file, berlin), calendar(), AccountKind.CALENDARIT, changes, berlin)
        assertEquals(4, n)
        val ops = db.outbox().forAccount("acc")
        assertEquals(
            listOf(Ops.EVENT_CREATE, Ops.OCCURRENCE_DELETE, Ops.OCCURRENCE_UPSERT, Ops.EVENT_CREATE, Ops.TASK_CREATE, Ops.TASK_CREATE),
            ops.map { it.op },
        )
        // Nobody gets invited from an imported invitation.
        assertTrue(ops.first().data!!.contains("\"attendees\":[]"))
        val events = db.events().observeLive().first().map { it.data }
        val standup = events.first { it.title == "Standup" }
        assertTrue(standup.attendees.isEmpty())
        assertNull(standup.organizerEmail)
        assertEquals("cal", standup.calendarId)
        assertEquals(2, standup.exDates.size)
        val tasks = db.tasks().observeLive().first().map { it.data }
        val parent = tasks.first { it.title == "Pack" }
        assertEquals(parent.id, tasks.first { it.title == "Socks" }.parentId)
    }

    @Test
    fun `a calendar without tasks takes only the appointments`() = runBlocking {
        val n = IcsImport.import(IcsImport.parse(file, berlin), calendar(allowsTasks = false), AccountKind.CALDAV, changes, berlin)
        assertEquals(2, n)
        assertTrue(db.tasks().observeLive().first().isEmpty())
    }
}
