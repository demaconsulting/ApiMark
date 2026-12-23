--! @file sequencer.vhd
--! @brief File-level description of the sequencer unit.
--!
--! The file holds the sequencer entity and its register-transfer architecture.

LIBRARY ieee;
USE ieee.std_logic_1164.ALL;

--! @brief Two-state sequencer entity.
ENTITY sequencer IS
    PORT (
        clk : IN  STD_LOGIC; --! Rising-edge clock input
        rst : IN  STD_LOGIC; --! Synchronous reset, active high
        run : OUT STD_LOGIC  --! High while the sequencer is running
    );
END ENTITY sequencer;

--! @brief Register-transfer architecture of the sequencer.
ARCHITECTURE rtl OF sequencer IS
    --! State machine states.
    TYPE state_t IS (idle, running);

    --! Status record of the sequencer.
    TYPE status_t IS RECORD
        state : state_t;
        ticks : NATURAL;
    END RECORD status_t;

    --! Reset value of the counter.
    CONSTANT RESET_VALUE : NATURAL := 0;

    --! Current state.
    SIGNAL state : state_t := idle;

    -- An undocumented signal is an implementation detail and is not listed
    SIGNAL scratch : STD_LOGIC;

    --! Returns the next state; its local declarations are not listed.
    FUNCTION next_state(s : state_t) RETURN state_t IS
        --! A constant local to the function body.
        CONSTANT LOCAL_LIMIT : NATURAL := 1;
    BEGIN
        IF s = idle THEN
            RETURN running;
        END IF;
        RETURN idle;
    END FUNCTION next_state;
BEGIN
    --! Advances the state on each clock edge.
    advance : PROCESS (clk)
    BEGIN
        IF rising_edge(clk) THEN
            IF rst = '1' THEN
                state <= idle;
            ELSE
                state <= next_state(state);
            END IF;
        END IF;
    END PROCESS advance;

    undocumented_proc : PROCESS (clk)
    BEGIN
        scratch <= clk;
    END PROCESS undocumented_proc;

    --! An unlabeled process has no name to list.
    PROCESS (state)
    BEGIN
        run <= '1' WHEN state = running ELSE '0';
    END PROCESS;

    gen : FOR i IN 0 TO 1 GENERATE
        --! A process nested in a generate statement is not listed.
        nested_proc : PROCESS (clk)
        BEGIN
        END PROCESS nested_proc;
    END GENERATE gen;
END ARCHITECTURE rtl;
