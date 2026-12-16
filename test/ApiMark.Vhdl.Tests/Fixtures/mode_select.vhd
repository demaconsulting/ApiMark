--! @brief Inverter with selectable modes.
--!
--! The inverter supports these modes:
--! - normal
--! - inverted
--!   - inverted with hold
--!
--! The modes are selected in this order:
--! 1. reset
--! 2. configure
entity mode_select is
  port (
    a : in  std_logic; --! Input signal
    y : out std_logic  --! Output signal
  );
end entity mode_select;
