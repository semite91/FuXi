import pytest

from step_timer import StepTiming, record, recording, timed_step


def test_steps_are_collected_in_the_order_they_end():
    with recording() as steps:
        with timed_step("first"):
            pass
        record("second", 1.23456)

    assert [step.step for step in steps] == ["first", "second"]
    assert steps[1] == StepTiming("second", 1.235)


def test_a_failing_step_is_still_timed():
    with recording() as steps:
        with pytest.raises(ValueError):
            with timed_step("broken"):
                raise ValueError

    assert [step.step for step in steps] == ["broken"]


def test_steps_outside_a_recorder_run_untimed():
    with timed_step("alone"):
        record("alone", 1.0)


def test_each_recorder_keeps_its_own_steps():
    with recording() as outer:
        with recording() as inner:
            record("inner step", 0.1)
        record("outer step", 0.1)

    assert [step.step for step in inner] == ["inner step"]
    assert [step.step for step in outer] == ["outer step"]
